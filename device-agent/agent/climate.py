"""Lectura del sensor de clima (temperatura + humedad).

DhtClimate usa un DHT22 real vía Adafruit Blinka/CircuitPython (HIL). FileClimate lee los
valores de un archivo, igual que FilePins en gpio.py, para correr el mismo agente sin
hardware (SIL). Opt-in vía CLIMATE_ENABLED: sin sensor cableado, el agente no intenta leer
nada y no toca los endpoints de temperatura/humedad.
"""
from pathlib import Path
from typing import NamedTuple, Optional, Protocol

from .config import Config


class Reading(NamedTuple):
    temperature: float
    humidity: float


class Climate(Protocol):
    def read(self) -> Optional[Reading]: ...


class DhtClimate:
    def __init__(self, pin: int):
        # Import diferido: adafruit-blinka/adafruit-circuitpython-dht sólo están instalados
        # en el venv dedicado de la Raspi (HIL), no en los runners de unit/SIL.
        import board
        import adafruit_dht

        self._sensor = adafruit_dht.DHT22(getattr(board, f"D{pin}"))

    def read(self) -> Optional[Reading]:
        try:
            temperature = self._sensor.temperature
            humidity = self._sensor.humidity
        except RuntimeError:
            # Fallo de lectura esperable por el timing del protocolo del DHT22 (checksum,
            # buffer incompleto); se reintenta en el próximo poll, no es un error del agente.
            return None
        if temperature is None or humidity is None:
            return None
        return Reading(temperature=temperature, humidity=humidity)


class FileClimate:
    """temperature y humidity son archivos <dir>/temperature y <dir>/humidity con un float."""

    def __init__(self, directory: str):
        self._dir = Path(directory)
        self._dir.mkdir(parents=True, exist_ok=True)

    def read(self) -> Optional[Reading]:
        try:
            temperature = float((self._dir / "temperature").read_text().strip())
            humidity = float((self._dir / "humidity").read_text().strip())
        except (FileNotFoundError, ValueError):
            return None
        return Reading(temperature=temperature, humidity=humidity)


def open_climate(cfg: Config) -> Optional[Climate]:
    if not cfg.climate_enabled:
        return None
    if cfg.gpio_backend == "gpiod":
        return DhtClimate(cfg.dht_pin)
    if cfg.gpio_backend == "file":
        return FileClimate(cfg.fake_gpio_dir)
    raise ValueError(f"GPIO_BACKEND desconocido: {cfg.gpio_backend}")
