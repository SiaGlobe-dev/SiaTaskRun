#!/usr/bin/env python3
"""Локальная веб-демка Silero TTS: страница + синтез в WAV.

  GET  /            страница (index.html)
  GET  /api/info    состояние: модель, голоса, готовность
  POST /api/tts     {"text": "...", "speaker": "baya", "rate": 48000} → audio/wav

Модель грузится лениво при первом запросе (5–10 с) и остаётся в памяти.

Запуск: python serve.py [порт]     (по умолчанию 8110)
"""
import io
import json
import os
import subprocess
import tempfile
import sys
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

from model_store import pin_store, status as store_status
from speech_text import normalize, reload_dictionary

HERE = Path(__file__).resolve().parent
DEFAULT_MODEL = "v5_6_ru"
KNOWN_SPEAKERS = ["aidar", "baya", "kseniya", "xenia", "eugene"]
ALLOWED_RATES = [48000, 24000, 8000]

_lock = threading.Lock()
_state = {"model": DEFAULT_MODEL, "speaker": "baya", "rate": 48000,
          "ready": False, "loading": False, "error": None, "tts": None,
          "load_ms": 0, "synth_ms": 0}


def load_engine():
    """Загружает модель один раз; потокобезопасно."""
    if _state["ready"]:
        return _state["tts"]
    with _lock:
        if _state["ready"]:
            return _state["tts"]
        _state["loading"] = True
        _state["error"] = None
        t0 = time.time()
        try:
            pin_store()                      # модели — в папке программы
            from silero_tts.silero_tts import SileroTTS
            _state["tts"] = SileroTTS(model_id=_state["model"], language="ru",
                                      speaker=_state["speaker"],
                                      sample_rate=_state["rate"], device="cpu")
            _state["ready"] = True
            _state["load_ms"] = int((time.time() - t0) * 1000)
        except Exception as e:                      # noqa: BLE001
            _state["error"] = f"{type(e).__name__}: {e}"
        finally:
            _state["loading"] = False
    return _state["tts"]


def _runtime_dir():
    """Каталог для временных файлов вне папки проекта: профиль, потом системный TEMP."""
    candidates = []
    base = os.environ.get("LOCALAPPDATA") or ""
    if base:
        candidates.append(Path(base) / "SileroTTS" / "tmp")
    candidates.append(Path(tempfile.gettempdir()) / "SileroTTS")
    if len(HERE.parents) > 2:
        candidates.append(HERE.parents[2] / "Targets" / "SileroTTS" / "tmp")
    for d in candidates:
        try:
            d.mkdir(parents=True, exist_ok=True)
            return d
        except OSError:
            continue
    return Path(tempfile.gettempdir())


def _temp_wav(prefix):
    """Временный WAV вне папки проекта: сначала системный TMP, потом Targets."""
    try:
        fd, name = tempfile.mkstemp(prefix=prefix + "_", suffix=".wav")
        os.close(fd)
        os.unlink(name)          # синтезатор сам создаст файл по этому пути
        return Path(name)
    except OSError:
        base = _runtime_dir()
        return base / "_%s_%d_%d.wav" % (prefix, os.getpid(), int(time.time() * 1000))


def synthesize_wav(text, speaker, rate):
    tts = load_engine()
    if tts is None:
        raise RuntimeError(_state["error"] or "модель не загрузилась")

    try:
        _state["speakers"] = tts.get_available_speakers()
    except Exception:
        pass

    if speaker and speaker != _state["speaker"]:
        tts.change_speaker(speaker)
        _state["speaker"] = speaker
    if rate and rate != _state["rate"]:
        tts.change_sample_rate(rate)
        _state["rate"] = rate

    tmp = _temp_wav("tts")
    t0 = time.time()
    tts.tts(text, str(tmp))
    _state["synth_ms"] = int((time.time() - t0) * 1000)
    data = tmp.read_bytes()
    tmp.unlink(missing_ok=True)
    return data


class Handler(BaseHTTPRequestHandler):
    server_version = "SileroTTS/1.0"

    def log_message(self, fmt, *args):
        pass

    def _send(self, code, body, ctype="application/json; charset=utf-8", extra=None):
        if isinstance(body, str):
            body = body.encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", ctype)
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        for k, v in (extra or {}).items():
            self.send_header(k, v)
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        if self.path.startswith("/api/normalize"):
            from urllib.parse import urlparse, parse_qs
            q = parse_qs(urlparse(self.path).query)
            src = (q.get("text") or [""])[0]
            reload_dictionary()
            self._send(200, json.dumps({"input": src, "normalized": normalize(src)},
                                       ensure_ascii=False))
            return

        if self.path.startswith("/api/info"):
            self._send(200, json.dumps({
                "model": _state["model"], "speaker": _state["speaker"],
                "rate": _state["rate"], "rates": ALLOWED_RATES,
                "speakers": _state.get("speakers") or KNOWN_SPEAKERS,
                "ready": _state["ready"],
            "models": store_status(), "loading": _state["loading"],
                "error": _state["error"], "load_ms": _state["load_ms"],
                "synth_ms": _state["synth_ms"],
            }, ensure_ascii=False))
            return
        if self.path in ("/", "/index.html"):
            page = HERE / "index.html"
            self._send(200, page.read_bytes(), "text/html; charset=utf-8")
            return
        self._send(404, json.dumps({"error": "нет такого пути"}, ensure_ascii=False))

    def do_POST(self):
        if self.path.startswith("/api/shutdown"):
            self._send(200, json.dumps({"ok": True, "stopping": True}))
            # выходим чуть позже, чтобы ответ успел уйти
            threading.Timer(0.3, lambda: os._exit(0)).start()
            return
        if not self.path.startswith("/api/tts"):
            self._send(404, json.dumps({"error": "нет такого пути"}, ensure_ascii=False))
            return
        try:
            length = int(self.headers.get("Content-Length", "0"))
            payload = json.loads(self.rfile.read(length).decode("utf-8") or "{}")
        except Exception as e:                      # noqa: BLE001
            self._send(400, json.dumps({"error": f"плохой JSON: {e}"}, ensure_ascii=False))
            return

        text = (payload.get("text") or "").strip()
        raw_text = text
        reload_dictionary()          # словарь можно править на ходу
        try:
            text = normalize(text)
        except Exception:
            text = raw_text or text
        if not text:
            self._send(400, json.dumps({"error": "пустой текст"}, ensure_ascii=False))
            return
        if len(text) > 2000:
            self._send(400, json.dumps({"error": "слишком длинный текст (до 2000 символов)"},
                                       ensure_ascii=False))
            return


        speaker = payload.get("speaker") or _state["speaker"]
        rate = int(payload.get("rate") or _state["rate"])
        if rate not in ALLOWED_RATES:
            rate = 48000

        t0 = time.time()
        try:
            wav = synthesize_wav(text, speaker, rate)
        except Exception as e:                      # noqa: BLE001
            self._send(500, json.dumps({"error": f"{type(e).__name__}: {e}"},
                                       ensure_ascii=False))
            return
        total = int((time.time() - t0) * 1000)
        self._send(200, wav, "audio/wav",
                   {"X-Synth-Ms": str(_state["synth_ms"]),
                    "X-Total-Ms": str(total),
                    "X-Speaker": str(speaker)})


def main():
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 8110
    srv = ThreadingHTTPServer(("127.0.0.1", port), Handler)
    print(f"Silero TTS демо: http://127.0.0.1:{port}/  (модель {DEFAULT_MODEL}, грузится при первом запросе)")
    threading.Thread(target=load_engine, daemon=True).start()   # прогрев
    srv.serve_forever()


if __name__ == "__main__":
    main()
