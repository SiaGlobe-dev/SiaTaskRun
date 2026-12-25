#!/usr/bin/env python3
"""Баланс Polza.ai — только текст, без окон и без озвучки.

Нужен программе SiaTaskRunAvl: она сама читает эту строку и проговаривает её
голосом Silero. Ключ ищется так (первое найденное побеждает):

1) путь из аргумента --key (абсолютный или относительный);
2) файл с таким именем рядом со скриптом (папка scripts);
3) файл с таким именем в папке ПРОГРАММЫ (рядом с EXE);
4) переменная окружения POLZA_API_KEY (в ней сам ключ).

Пример:
    python balance_polza.py --key polza.key

Суммы Polza отдаёт в рублях, строками с восемью знаками после точки.
Берём версию 2: там amount — весь кошелёк, available — сколько можно потратить.
"""
import argparse
import json
import os
import ssl
import sys
import urllib.request

# Числа словами: Silero иначе читает «1» как «одно» — «двадцать одно рубль».
try:
    from ru_num import money as money_in_words
except ImportError:  # pragma: no cover
    money_in_words = None

# Русский текст всегда в UTF-8, даже когда вывод забирает другая программа.
try:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
except Exception:
    pass

URL = "https://polza.ai/api/v2/balance"
DEFAULT_NAME = "polza.key"

HERE = os.path.dirname(os.path.abspath(__file__))          # ...\scripts
PROGRAM_DIR = os.path.dirname(HERE)                        # папка программы (рядом с EXE)


def read_key(path):
    """Прочитать ключ из файла: пустая строка, если файла нет или он пустой."""
    try:
        with open(path, "r", encoding="utf-8-sig") as f:
            return f.read().strip()
    except OSError:
        return ""


def key_candidates(name):
    """Где искать файл ключа, по порядку."""
    name = name or DEFAULT_NAME
    if os.path.isabs(name):
        return [name]
    return [
        os.path.abspath(name),              # как есть — от текущей папки
        os.path.join(HERE, name),           # рядом со скриптом
        os.path.join(PROGRAM_DIR, name),    # рядом с EXE
    ]


def find_key(name):
    """Вернуть (ключ, путь к файлу) или ("", "")."""
    for path in key_candidates(name):
        text = read_key(path)
        if text:
            return text, path
    env = (os.environ.get("POLZA_API_KEY") or "").strip()
    if env:
        return env, "переменная POLZA_API_KEY"
    return "", ""


def fetch(key):
    req = urllib.request.Request(URL, headers={"Authorization": "Bearer " + key})
    try:
        with urllib.request.urlopen(req, timeout=25) as r:
            return json.loads(r.read().decode("utf-8"))
    except ssl.SSLError:
        ctx = ssl._create_unverified_context()
        with urllib.request.urlopen(req, timeout=25, context=ctx) as r:
            return json.loads(r.read().decode("utf-8"))


def plural(n, forms):
    """Русское склонение: (один, два, много)."""
    n = abs(int(n)) % 100
    if 11 <= n <= 19:
        return forms[2]
    d = n % 10
    if d == 1:
        return forms[0]
    if 2 <= d <= 4:
        return forms[1]
    return forms[2]


def money_words(amount):
    """871.34 -> «восемьсот семьдесят один рубль тридцать четыре копейки».

    Числа — словами и с правильным родом: «один рубль», «одна копейка».
    """
    if money_in_words is not None:
        return money_in_words(amount, "RUB")

    try:
        value = float(str(amount).replace(",", "."))
    except (TypeError, ValueError):
        return str(amount)

    total = int(round(value * 100))
    rub, kop = divmod(total, 100)

    parts = ["%d %s" % (rub, plural(rub, ("рубль", "рубля", "рублей")))]
    if kop:
        parts.append("%d %s" % (kop, plural(kop, ("копейка", "копейки", "копеек"))))
    return " ".join(parts)


def rub_digits(amount):
    """59.43 -> «59.43 руб»: сумма цифрами для плашки и журнала.

    Голос её не читает: программа снимает ведущие скобки перед озвучкой —
    дальше та же сумма идёт словами («пятьдесят девять рублей сорок три копейки»).
    """
    try:
        value = float(str(amount).replace(",", "."))
    except (TypeError, ValueError):
        return ""
    return "%.2f руб" % value


def main():
    p = argparse.ArgumentParser(description="Баланс Polza.ai")
    p.add_argument("--key", default=DEFAULT_NAME, help="файл с ключом API (можно просто имя)")
    p.add_argument("--what", default="balance", choices=["balance", "available", "both"],
                   help="что называть: balance — баланс, available — доступно, both — обе суммы")
    a = p.parse_args()

    key, where = find_key(a.key)
    if not key:
        print("Баланс Polza: ключ не найден (%s)" % a.key)
        return 1

    try:
        data = fetch(key)
    except Exception as e:
        print("Баланс Polza: не удалось получить (%s)" % type(e).__name__)
        return 1

    amount = data.get("amount")
    available = data.get("available")

    if amount is None:
        print("Баланс Polza: пусто")
        return 1

    # По умолчанию называем ОДНУ сумму — баланс. Резерв («доступно») бывает
    # чуть меньше, и в голосе это звучало как две разные цифры подряд.
    what = (a.what or "balance").lower()

    if what == "available" and available is not None:
        shown = available
        text = "Баланс Polza: доступно %s" % money_words(available)
    elif what == "both" and available is not None:
        shown = amount
        text = "Баланс Polza: %s, доступно %s" % (money_words(amount), money_words(available))
    else:
        shown = amount
        text = "Баланс Polza: %s" % money_words(amount)

    # Сумма цифрами — впереди, в скобках: её видно на плашке и в журнале.
    digits = rub_digits(shown)
    print("(%s) %s" % (digits, text) if digits else text)
    return 0


if __name__ == "__main__":
    sys.exit(main())
