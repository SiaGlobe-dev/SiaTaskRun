#!/usr/bin/env python3
"""Баланс DeepSeek — только текст, без окон и без озвучки.

Нужен программе SiaTaskRunAvl: она сама читает эту строку и проговаривает её
голосом Silero. Ключ ищется так (первое найденное побеждает):

1) путь из аргумента --key (абсолютный или относительный);
2) файл с таким именем в приватной папке _private рядом с программой;
3) файл с таким именем рядом со скриптом (папка scripts);
4) файл с таким именем в папке ПРОГРАММЫ (рядом с EXE);
5) переменная окружения DEEPSEEK_API_KEY (в ней сам ключ).

Так в деле достаточно написать «--key deepseek.key», а ключ положить в
папку _private рядом с SiaTaskRun.exe (она не входит в артефакты сборки).

В ответе API balance_infos может содержать USD и CNY. Для плашки показываем
итог в долларах и точные положительные юани рядом: (USD $ / CNY ¥). Долларовый
итог = ненулевой остаток USD + положительный CNY, пересчитанный по курсу CNY/USD.
Курс берётся из кэша или с cbr.ru; без сети используется сохранённый кэш или
резервный коэффициент. Голос произносит только долларовую сумму словами.

Пример:
    python balance.py --key deepseek.key
"""
import argparse
import json
import os
import ssl
import sys
import time
import urllib.request
import xml.etree.ElementTree as ET

# Числа словами: Silero иначе читает «1» как «одно» — «двадцать одно доллар».
# Модуль лежит рядом, в папке scripts; если его нет — работаем по-старому.
try:
    from ru_num import money as money_in_words
except ImportError:  # pragma: no cover
    money_in_words = None

# Русский текст всегда в UTF-8, даже когда вывод забирает другая программа.
try:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
except Exception:
    pass

URL = "https://api.deepseek.com/user/balance"
DEFAULT_NAME = "deepseek.key"
RATE_URL = "https://www.cbr.ru/scripts/XML_daily.asp"
RATE_CACHE_TTL = 6 * 60 * 60          # обновлять курс ЦБ не чаще раза в 6 часов
RATE_TIMEOUT = 15                     # секунд на открытый источник курса
FALLBACK_CNY_USD = 0.149              # резерв: 1 CNY ≈ 0.149 USD, если кэша и сети нет

HERE = os.path.dirname(os.path.abspath(__file__))          # ...\scripts
PROGRAM_DIR = os.path.dirname(HERE)                        # папка программы (рядом с EXE)
PRIVATE_DIR = os.path.join(PROGRAM_DIR, "_private")        # приватная папка ключей
CACHE_DIR = os.path.join(PROGRAM_DIR, "cache")             # кэш курса (не секрет)
RATE_CACHE = os.path.join(CACHE_DIR, "cny_usd_rate.json")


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
        os.path.join(PRIVATE_DIR, name),    # приватная папка рядом с программой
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
    env = (os.environ.get("DEEPSEEK_API_KEY") or "").strip()
    if env:
        return env, "переменная DEEPSEEK_API_KEY"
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


def money_words(amount, currency):
    """0.47 USD -> «ноль долларов сорок семь центов»: голос читает понятно.

    Числа пишем СЛОВАМИ и с правильным родом: «двадцать один доллар»,
    «одна копейка», а не «двадцать одно доллар».
    """
    if money_in_words is not None:
        return money_in_words(amount, currency)

    try:
        value = float(str(amount).replace(",", "."))
    except (TypeError, ValueError):
        return str(amount)

    total = int(round(value * 100))
    major_val, minor_val = divmod(total, 100)

    if currency == "CNY":
        major = ("юань", "юаня", "юаней")
        minor = ("фэнь", "фэня", "фэней")
    else:
        major = ("доллар", "доллара", "долларов")
        minor = ("цент", "цента", "центов")

    parts = ["%d %s" % (major_val, plural(major_val, major))]
    if minor_val:
        parts.append("%d %s" % (minor_val, plural(minor_val, minor)))
    return " ".join(parts)


def money_digits(amount, currency):
    """2.37 USD -> «2.37 $»: сумма цифрами, которую человек видит на плашке.

    Голос её не читает: программа снимает ведущие скобки перед озвучкой,
    потому что дальше та же сумма идёт словами («два доллара тридцать семь центов»).
    """
    try:
        value = float(str(amount).replace(",", "."))
    except (TypeError, ValueError):
        return ""

    sign = {"USD": "$", "EUR": "€", "CNY": "¥"}.get((currency or "USD").upper())
    if not sign:
        sign = (currency or "USD").upper()
    return "%.2f %s" % (value, sign)


def amount_number(amount):
    """Сумма строкой/числом -> float; None, если разобрать не удалось."""
    try:
        return float(str(amount).replace(",", ".").strip())
    except (TypeError, ValueError):
        return None


def fetch_cbr_cny_usd():
    """Курс CNY/USD с открытого XML ЦБ РФ: (сколько USD за 1 CNY, дата ЦБ)."""
    req = urllib.request.Request(RATE_URL, headers={"User-Agent": "SiaTaskRun/1.0"})
    with urllib.request.urlopen(req, timeout=RATE_TIMEOUT) as r:
        raw = r.read()
    root = ET.fromstring(raw)
    rub = {}
    for valute in root.findall("Valute"):
        code = (valute.findtext("CharCode") or "").strip().upper()
        if code not in ("USD", "CNY"):
            continue
        try:
            nominal = float((valute.findtext("Nominal") or "1").replace(",", ".").strip())
            value = float((valute.findtext("Value") or "").replace("\xa0", "").replace(" ", "").replace(",", "."))
        except ValueError:
            continue
        if nominal > 0 and value > 0:
            rub[code] = value / nominal   # рублей за 1 единицу валюты
    if "USD" not in rub or "CNY" not in rub:
        raise ValueError("в ответе ЦБ нет USD или CNY")
    rate = rub["CNY"] / rub["USD"]      # USD за 1 CNY
    if not 0.01 < rate < 1:
        raise ValueError("неправдоподобный курс CNY/USD")
    return rate, root.attrib.get("Date", "")


def read_rate_cache():
    """(курс, время сохранения) из кэша; (None, 0), если кэша нет или он битый."""
    try:
        with open(RATE_CACHE, "r", encoding="utf-8") as f:
            data = json.load(f)
        rate = float(data.get("rate"))
        fetched_at = float(data.get("fetched_at") or 0)
        if rate > 0 and fetched_at > 0:
            return rate, fetched_at
    except (OSError, ValueError, TypeError):
        pass
    return None, 0.0


def write_rate_cache(rate):
    """Сохранить курс в cache\\cny_usd_rate.json; ошибка записи не должна ломать баланс."""
    try:
        os.makedirs(CACHE_DIR, exist_ok=True)
        data = {
            "pair": "CNY/USD",
            "rate": rate,
            "source": RATE_URL,
            "fetched_at": time.time(),
        }
        tmp = RATE_CACHE + ".tmp"
        with open(tmp, "w", encoding="utf-8") as f:
            json.dump(data, f, ensure_ascii=False, indent=2)
        os.replace(tmp, RATE_CACHE)
    except OSError:
        pass


def get_cny_usd_rate():
    """Свежий кэш -> ЦБ РФ -> устаревший кэш -> резервный коэффициент."""
    cached, fetched_at = read_rate_cache()
    age = time.time() - fetched_at
    if cached is not None and 0 <= age < RATE_CACHE_TTL:
        return cached
    try:
        rate, _date = fetch_cbr_cny_usd()
        write_rate_cache(rate)
        return rate
    except Exception:
        if cached is not None:
            return cached
        return FALLBACK_CNY_USD


def summarize_balances(infos, rate):
    """Свести USD и CNY в долларовый итог и точные положительные юани.

    Ненулевые остатки USD (в том числе отрицательные) суммируются как есть.
    Положительный CNY пересчитывается в USD по rate (USD за 1 CNY) и тоже
    включается в total_usd. Для строки карточки отдельно сохраняется точная
    сумма положительных юаней (без пересчёта).
    """
    usd_nonzero = 0.0
    cny_positive = 0.0
    cny_zero = False
    has_positive = False
    for info in infos:
        if not isinstance(info, dict):
            continue
        currency = (info.get("currency") or "").upper()
        value = amount_number(info.get("total_balance") or "0")
        if value is None:
            value = 0.0
        if value > 0:
            has_positive = True
        if currency == "USD" and value != 0:
            usd_nonzero += value
        elif currency == "CNY":
            if value > 0:
                cny_positive += value
            elif value == 0:
                cny_zero = True
    return {
        "total_usd": usd_nonzero + cny_positive * rate,
        "usd_nonzero": usd_nonzero,
        "cny_positive": cny_positive,
        "cny_zero": cny_zero,
        "has_positive": has_positive,
    }


def main():
    p = argparse.ArgumentParser(description="Баланс DeepSeek")
    p.add_argument("--key", default=DEFAULT_NAME, help="файл с ключом API (можно просто имя)")
    a = p.parse_args()

    key, where = find_key(a.key)
    if not key:
        print("Баланс DeepSeek: ключ не найден (%s)" % a.key)
        return 1

    try:
        data = fetch(key)
    except Exception as e:
        print("Баланс DeepSeek: не удалось получить (%s)" % type(e).__name__)
        return 1

    infos = data.get("balance_infos") or []
    if not infos:
        print("Баланс DeepSeek: пусто")
        return 1

    if not any(isinstance(info, dict) for info in infos):
        print("Баланс DeepSeek: пусто")
        return 1
    rate = get_cny_usd_rate()
    totals = summarize_balances(infos, rate)
    total_usd = round(totals["total_usd"], 2)
    if total_usd == 0:
        total_usd = 0.0
    available = bool(data.get("is_available"))
    # Цифры в скобках видны на плашке и в журнале: итог USD и точные юани.
    # Голос читает только долларовую сумму словами (скобки снимает SiaTaskRun).
    digits_list = [money_digits(total_usd, "USD")]
    if totals["cny_positive"] > 0:
        digits_list.append(money_digits(totals["cny_positive"], "CNY"))
    elif not totals["has_positive"] and totals["cny_zero"]:
        digits_list.append(money_digits("0", "CNY"))
    digits = " / ".join(d for d in digits_list if d)
    head = "(%s) " % digits if digits else ""
    words = money_words(total_usd, "USD")
    if not totals["has_positive"]:
        status = "баланс исчерпан"
    else:
        status = "доступен" if available else "недоступен"
    print("%sБаланс DeepSeek: %s, %s" % (head, words, status))
    return 0


if __name__ == "__main__":
    sys.exit(main())
