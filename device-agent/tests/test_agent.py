import threading

import pytest
import requests

from agent.climate import FileClimate, Reading, open_climate
from agent.config import Config
from agent.core import Agent
from agent.gpio import FilePins


class FakePins:
    def __init__(self):
        self.input = 0
        self.writes: list[int] = []
        self.closed = False

    def read_input(self) -> int:
        return self.input

    def write_output(self, value: int) -> None:
        self.writes.append(value)

    def close(self) -> None:
        self.closed = True


class FakeBackend:
    def __init__(self):
        self.sensors = {
            1: {"id": 1, "name": "T1", "type": "Temperature", "value": 22.5, "status": "Active"},
            2: {"id": 2, "name": "H1", "type": "Humidity", "value": 45.0, "status": "Active"},
            11: {"id": 11, "name": "DOOR1", "type": "Door", "value": 0.0, "status": "Active"},
            12: {"id": 12, "name": "RELAY1", "type": "Relay", "value": 0.0, "status": "Active"},
        }
        self.puts: list[dict] = []
        self.fail = False

    def get_sensor(self, sensor_id: int) -> dict:
        if self.fail:
            raise requests.ConnectionError("backend caído")
        return dict(self.sensors[sensor_id])

    def put_sensor(self, sensor: dict) -> dict:
        if self.fail:
            raise requests.ConnectionError("backend caído")
        self.puts.append(sensor)
        self.sensors[sensor["id"]] = dict(sensor)
        return sensor


class FakeClock:
    def __init__(self):
        self.now = 0.0

    def __call__(self) -> float:
        return self.now


class FakeClimate:
    def __init__(self, reading: Reading | None = Reading(temperature=21.0, humidity=40.0)):
        self.reading = reading

    def read(self) -> Reading | None:
        return self.reading


@pytest.fixture
def cfg():
    return Config.from_env({"BACKEND_URL": "http://backend", "REPORT_INTERVAL": "2", "POLL_INTERVAL": "0.01"})


@pytest.fixture
def cfg_climate():
    return Config.from_env({
        "BACKEND_URL": "http://backend",
        "REPORT_INTERVAL": "2",
        "POLL_INTERVAL": "0.01",
        "CLIMATE_ENABLED": "true",
        "CLIMATE_POLL_INTERVAL": "1",
    })


@pytest.fixture
def parts(cfg):
    pins, backend, clock = FakePins(), FakeBackend(), FakeClock()
    return Agent(cfg, pins, backend, clock=clock), pins, backend, clock


def test_reporta_entrada_al_cambiar(parts):
    agent, pins, backend, _ = parts
    agent.step()
    pins.input = 1
    agent.step()
    assert [p["value"] for p in backend.puts] == [0, 1]
    assert backend.puts[-1]["name"] == "DOOR1"


def test_no_reporta_sin_cambio_hasta_el_heartbeat(parts):
    agent, _, backend, clock = parts
    agent.step()
    clock.now = 1.0
    agent.step()
    assert len(backend.puts) == 1
    clock.now = 2.5
    agent.step()
    assert len(backend.puts) == 2


def test_aplica_comando_del_relay(parts):
    agent, pins, backend, _ = parts
    backend.sensors[12]["value"] = 1.0
    agent.step()
    assert pins.writes == [1]
    agent.step()
    assert pins.writes == [1], "no reescribe la salida si el comando no cambió"
    backend.sensors[12]["value"] = 0.0
    agent.step()
    assert pins.writes == [1, 0]


def test_sobrevive_a_backend_caido(parts):
    agent, pins, backend, _ = parts
    backend.fail = True
    agent.step()
    backend.fail = False
    pins.input = 1
    agent.step()
    assert backend.puts[-1]["value"] == 1


def test_run_deja_salida_en_cero_al_detenerse(parts):
    agent, pins, backend, _ = parts
    backend.sensors[12]["value"] = 1.0
    stop = threading.Event()
    t = threading.Thread(target=agent.run, args=(stop,))
    t.start()
    stop.set()
    t.join(timeout=2)
    assert pins.writes[-1] == 0
    assert pins.closed


def test_file_pins(tmp_path):
    pins = FilePins(str(tmp_path), input_line=27, output_line=22)
    assert pins.read_input() == 0
    (tmp_path / "27").write_text("1")
    assert pins.read_input() == 1
    pins.write_output(1)
    assert (tmp_path / "22").read_text() == "1"


def test_config_requiere_backend_url():
    with pytest.raises(ValueError):
        Config.from_env({})


def test_climate_deshabilitado_no_reporta_nada(parts):
    agent, _, backend, _ = parts
    agent.step()
    assert all(p["name"] not in ("T1", "H1") for p in backend.puts)


def test_reporta_clima_cuando_esta_habilitado(cfg_climate):
    pins, backend, clock = FakePins(), FakeBackend(), FakeClock()
    agent = Agent(cfg_climate, pins, backend, clock=clock, climate=FakeClimate())
    agent.step()
    assert [p for p in backend.puts if p["name"] == "T1"][-1]["value"] == 21.0
    assert [p for p in backend.puts if p["name"] == "H1"][-1]["value"] == 40.0


def test_no_reporta_clima_mas_rapido_que_climate_poll_interval(cfg_climate):
    pins, backend, clock = FakePins(), FakeBackend(), FakeClock()
    agent = Agent(cfg_climate, pins, backend, clock=clock, climate=FakeClimate())
    agent.step()
    assert len([p for p in backend.puts if p["name"] == "T1"]) == 1
    clock.now = 0.5  # < climate_poll_interval (1s)
    agent.step()
    assert len([p for p in backend.puts if p["name"] == "T1"]) == 1
    clock.now = 1.5
    agent.step()
    assert len([p for p in backend.puts if p["name"] == "T1"]) == 2


def test_lectura_fallida_del_dht22_no_reporta(cfg_climate):
    pins, backend, clock = FakePins(), FakeBackend(), FakeClock()
    agent = Agent(cfg_climate, pins, backend, clock=clock, climate=FakeClimate(reading=None))
    agent.step()
    assert all(p["name"] not in ("T1", "H1") for p in backend.puts)


def test_sobrevive_a_backend_caido_en_clima(cfg_climate):
    pins, backend, clock = FakePins(), FakeBackend(), FakeClock()
    backend.fail = True
    agent = Agent(cfg_climate, pins, backend, clock=clock, climate=FakeClimate())
    agent.step()  # no debe levantar excepción
    assert backend.puts == []


def test_file_climate(tmp_path):
    climate = FileClimate(str(tmp_path))
    assert climate.read() is None
    (tmp_path / "temperature").write_text("23.4")
    (tmp_path / "humidity").write_text("55.1")
    assert climate.read() == Reading(temperature=23.4, humidity=55.1)


def test_open_climate_deshabilitado_devuelve_none():
    cfg = Config.from_env({"BACKEND_URL": "http://backend"})
    assert open_climate(cfg) is None


def test_open_climate_con_backend_file(tmp_path):
    cfg = Config.from_env({
        "BACKEND_URL": "http://backend",
        "CLIMATE_ENABLED": "true",
        "GPIO_BACKEND": "file",
        "FAKE_GPIO_DIR": str(tmp_path),
    })
    assert isinstance(open_climate(cfg), FileClimate)
