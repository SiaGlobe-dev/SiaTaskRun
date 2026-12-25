"""Хранилище моделей Silero.

Модели — это данные программы, поэтому лежат в её папке:

    Projects\\SileroTTS\\Models\\silero_models\\*.pt
    Projects\\SileroTTS\\Models\\latest_silero_models.yml

Пакет `silero-tts` по умолчанию складывает веса внутрь Python-окружения
(`site-packages/silero_tts/silero_models`). Это неудобно: переустановка venv
уносит 400+ МБ моделей, а сама программа выглядит «пустой».

Приём простой: пакет вычисляет путь от `__file__` модуля, поэтому перед
импортом подменяем это значение на путь внутри папки программы. Тогда и веса,
и конфиг моделей читаются и пишутся в `Models`, а venv остаётся чистым.
"""

from __future__ import annotations

import os
from pathlib import Path

HERE = Path(__file__).resolve().parent


def _models_dir() -> Path:
    """Папка моделей: переменная окружения SILERO_MODELS_DIR, иначе sibling папка Models.

    Программа передаёт путь из своего config.json (voice.models_dir), поэтому модели
    могут лежать одной общей папкой для всех программ, а не копией у каждой.
    """
    env = (os.environ.get("SILERO_MODELS_DIR") or "").strip()
    if env:
        return Path(env)
    return HERE.parent / "Models"


MODELS_DIR = _models_dir()                   # по умолчанию Projects\SileroTTS\Models
STORE_DIR = MODELS_DIR / "silero_models"
CONFIG_FILE = MODELS_DIR / "latest_silero_models.yml"


def pin_store():
    """Привязывает кэш моделей silero-tts к папке программы."""
    STORE_DIR.mkdir(parents=True, exist_ok=True)
    import silero_tts.silero_tts as impl

    # пакет берёт os.path.dirname(__file__) — подставляем каталог Models
    impl.__file__ = str(MODELS_DIR / "silero_tts.py")
    return impl


def status() -> dict:
    """Что лежит в хранилище — для диагностики."""
    files = sorted(STORE_DIR.glob("*.pt")) if STORE_DIR.exists() else []
    total = sum(f.stat().st_size for f in files) if files else 0
    return {
        "models_dir": str(MODELS_DIR),
        "config": CONFIG_FILE.is_file(),
        "files": [f.name for f in files],
        "size_mb": round(total / 1024 / 1024, 1),
    }
