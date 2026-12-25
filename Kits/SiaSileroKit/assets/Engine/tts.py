#!/usr/bin/env python3
"""Silero TTS — синтез русской речи в WAV (CLI).

Использует обёртку `silero-tts` (класс SileroTTS): сама скачивает конфиг моделей
и нужную модель при первом запуске, поддерживает v4_ru и v5_*.

Примеры:
    python tts.py "Привет! Это проверка синтеза речи."
    python tts.py "Текст" -o out/hello.wav --speaker aidar --model v5_6_ru
    python tts.py --file text.txt -o out/book.wav
    python tts.py --list-speakers
    python tts.py --list-models

Голоса v5_6_ru: aidar, baya, kseniya, xenia, eugene.
"""
import argparse
import sys
import time
from pathlib import Path

from model_store import pin_store
from speech_text import normalize

DEFAULT_MODEL = "v5_6_ru"          # v4_ru — стабильная классика, v5_6_ru — новее
DEFAULT_SPEAKER = "baya"
DEFAULT_RATE = 48000

HERE = Path(__file__).resolve().parent
# результаты — вне проекта: D:\Harness\Targets\SileroTTS\out
OUT_DIR = HERE.parents[2] / "Targets" / "SileroTTS" / "out"

KNOWN_SPEAKERS = ["aidar", "baya", "kseniya", "eugene"]


def list_models():
    pin_store()
    from silero_tts.silero_tts import SileroTTS  # noqa: F401  (проверка импорта)
    import silero_tts.silero_tts as impl
    cfg = impl.SileroTTS.download_models_config_static()
    for lang in ("ru", "en"):
        models = cfg.get(lang) if isinstance(cfg, dict) else None
        if isinstance(models, dict):
            models = list(models)
        print(f"{lang}: {', '.join(models or [])}")
    print("\nДля русского обычно: v5_6_ru (свежая), v4_ru (стабильная), v3_1_ru")


def synthesize(text, out_path, model_id, language, speaker, rate, device, threads):
    from silero_tts.silero_tts import SileroTTS

    t0 = time.time()
    tts = SileroTTS(model_id=model_id, language=language, speaker=speaker,
                    sample_rate=rate, device=device, num_threads=threads)
    t_load = time.time() - t0

    out_path.parent.mkdir(parents=True, exist_ok=True)
    t1 = time.time()
    spoken = normalize(text)          # латиница -> русское произношение
    if spoken != text:
        print(f"произношение: {spoken}")
    tts.tts(spoken, str(out_path))
    t_synth = time.time() - t1

    size = out_path.stat().st_size
    print(f"модель {model_id}, голос {speaker}, {rate} Гц")
    print(f"загрузка модели: {t_load:.1f} с, синтез: {t_synth:.1f} с, файл: {size / 1024:.0f} КБ")
    print(f"готово: {out_path}")
    return out_path


def main():
    p = argparse.ArgumentParser(description="Silero TTS → WAV")
    p.add_argument("text", nargs="?", help="текст для озвучки")
    p.add_argument("-o", "--out", default=str(OUT_DIR / "speech.wav"), help="куда сохранить WAV")
    p.add_argument("--file", help="взять текст из файла (UTF-8)")
    p.add_argument("--model", default=DEFAULT_MODEL, help=f"модель (по умолчанию {DEFAULT_MODEL})")
    p.add_argument("--language", default="ru", help="язык (ru/en)")
    p.add_argument("--speaker", default=DEFAULT_SPEAKER, help="голос")
    p.add_argument("--rate", type=int, default=DEFAULT_RATE, help="частота дискретизации")
    p.add_argument("--device", default="cpu", help="cpu или cuda")
    p.add_argument("--threads", type=int, default=6, help="потоков CPU")
    p.add_argument("--list-speakers", action="store_true", help="показать известные голоса")
    p.add_argument("--list-models", action="store_true", help="показать модели")
    a = p.parse_args()

    if a.list_speakers:
        print(f"голоса для {a.model}: {', '.join(KNOWN_SPEAKERS)}")
        return 0
    if a.list_models:
        list_models()
        return 0

    text = a.text
    if a.file:
        text = Path(a.file).read_text(encoding="utf-8")
    if not text or not text.strip():
        p.error("нужен текст: аргументом или через --file")

    synthesize(text.strip(), Path(a.out), a.model, a.language, a.speaker,
               a.rate, a.device, a.threads)
    return 0


if __name__ == "__main__":
    sys.exit(main())
