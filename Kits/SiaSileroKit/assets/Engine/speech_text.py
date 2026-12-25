"""Приведение текста к русскому произношению для Silero TTS.

Модель обучалась на русском и латиницу читает плохо: «Silero» превращается в
нечитаемое бормотание. Поэтому перед синтезом:

1. известные термины заменяются по словарю `pronounce.json`
   (Silero -> Силеро, TTS -> ти-ти-эс, ...);
2. аббревиатуры из заглавных латинских букв читаются по буквам
   (API -> эй-пи-ай);
3. остальные латинские слова транслитерируются по правилам
   (Python -> питон, Windows -> виндовс).

Словарь можно править без кода: `Engine/pronounce.json`:

    { "words": { "Silero": "Силеро", "TTS": "ти-ти-эс" } }

Ключи сравниваются без учёта регистра, как отдельные слова.
"""

from __future__ import annotations

import json
import re
from pathlib import Path

HERE = Path(__file__).resolve().parent
DICT_PATH = HERE / "pronounce.json"

_WORD_RE = re.compile(r"[A-Za-z][A-Za-z0-9'\-\._]*")
_VERSION_RE = re.compile(r"^v(\d+(?:_\d+)*)(?:_([A-Za-z]{2,}))?$", re.I)

# буквы для побуквенного чтения (латинские аббревиатуры)
_LETTERS = {
    "a": "эй", "b": "би", "c": "си", "d": "ди", "e": "и", "f": "эф",
    "g": "джи", "h": "эйч", "i": "ай", "j": "джей", "k": "кей", "l": "эл",
    "m": "эм", "n": "эн", "o": "оу", "p": "пи", "q": "кью", "r": "ар",
    "s": "эс", "t": "ти", "u": "ю", "v": "ви", "w": "дабл-ю", "x": "экс",
    "y": "уай", "z": "зед",
}

# правила транслитерации: сначала длинные сочетания
_PAIRS = [
    ("sch", "ш"), ("tch", "ч"), ("sh", "ш"), ("ch", "ч"), ("th", "т"),
    ("ph", "ф"), ("ck", "к"), ("qu", "кв"), ("oo", "у"), ("ee", "и"),
    ("ea", "и"), ("ou", "оу"), ("ow", "оу"), ("ai", "эй"), ("ay", "эй"),
    ("ey", "и"), ("oa", "оу"), ("ie", "и"), ("ya", "я"), ("yu", "ю"),
    ("yo", "йо"), ("ja", "я"), ("ju", "ю"), ("jo", "йо"),
]

_SINGLE = {
    "a": "а", "b": "б", "c": "к", "d": "д", "e": "е", "f": "ф", "g": "г",
    "h": "х", "i": "и", "j": "дж", "k": "к", "l": "л", "m": "м", "n": "н",
    "o": "о", "p": "п", "q": "к", "r": "р", "s": "с", "t": "т", "u": "у",
    "v": "в", "w": "в", "x": "кс", "y": "и", "z": "з",
}


class Pronouncer:
    def __init__(self, dict_path: Path | None = None):
        self.dict_path = dict_path or DICT_PATH
        self.words: dict[str, str] = {}
        self.reload()

    def reload(self) -> None:
        self.words = {}
        try:
            data = json.loads(self.dict_path.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            return
        for key, value in (data.get("words") or {}).items():
            self.words[key.strip().lower()] = str(value)

    def _spell(self, word: str) -> str:
        return "-".join(_LETTERS.get(ch, ch) for ch in word.lower() if ch.isalpha())

    def _translit(self, word: str) -> str:
        low = word.lower()
        out: list[str] = []
        i = 0
        while i < len(low):
            pair = low[i:i + 2]
            for src, dst in _PAIRS:
                if pair == src:
                    out.append(dst)
                    i += 2
                    break
            else:
                ch = low[i]
                out.append(_SINGLE.get(ch, ch if not ch.isascii() else ""))
                i += 1
        text = "".join(out)
        # удвоенные согласные в русском читаются как одна
        text = re.sub(r"(.)\1", r"\1", text)
        return text

    def _replace(self, match: re.Match) -> str:
        token = match.group(0).rstrip("._-")
        known = self.words.get(token.lower())
        if known:
            return known
        version = _VERSION_RE.match(token)
        if version:
            numbers = version.group(1).replace("_", " ")
            lang = version.group(2)
            tail = " " + self._translit(lang) if lang else ""
            return f"версия {numbers}{tail}"

        letters = [ch for ch in token if ch.isalpha()]
        # аббревиатура: только заглавные, до 5 букв (API, TTS, ESP, USB)
        if letters and all(ch.isupper() for ch in letters) and len(letters) <= 5:
            return self._spell("".join(letters))
        # слово с цифрами (ESP32, WebView2): цифры произносим как есть
        return re.sub(r"[A-Za-z]+", lambda m: self._translit(m.group(0)), token)

    def normalize(self, text: str) -> str:
        if not text:
            return text
        return _WORD_RE.sub(self._replace, text)


_DEFAULT = Pronouncer()


def normalize(text: str) -> str:
    """Текст, готовый к синтезу: латиница заменена русским произношением."""
    return _DEFAULT.normalize(text)


def reload_dictionary() -> None:
    _DEFAULT.reload()
