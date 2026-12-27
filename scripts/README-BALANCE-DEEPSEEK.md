# Баланс DeepSeek — формат USD/CNY, озвучка и устройство `balance.py`

Актуально на **24.12.2026**. Источник: `C:\SiaGlobe\RELEASE-STORE\SiaTaskRun\scripts\balance.py`.

> **Расположение.** В `C:\SiaGlobe\RELEASE-STORE\SiaTaskClock` Python-кода балансов нет:
> там часы, погода и виджеты. Баланс DeepSeek считает дело `task_deepseek_balance`
> программы **SiaTaskRun**, код — в её `scripts\balance.py`. В папке SiaTaskClock лежит
> только короткий README-указатель.

## Формат вывода

На плашке SiaTaskRun (и в журнале) выводится одна строка: сначала **долларовый итог**,
затем через ` / ` точные положительные **юани со счёта**:

```text
(3.82 $ / 27.73 ¥) Баланс DeepSeek: три доллара восемьдесят два цента, доступен
```

- Скобочная группа `(USD $ / CNY ¥)` — для глаз: её видно на плашке и в журнале.
- После `Баланс DeepSeek:` идут **только доллары и центы словами** через `ru_num.py`.
- SiaTaskRun перед озвучкой снимает ведущую группу в скобках (`VoiceText()`), поэтому
  Silero не произносит ни юани, ни «фэни», ни знак `¥`, ни сумму дважды.
- Если положительных юаней нет (CNY равен нулю и есть положительный USD), показывается
  только долларовая часть: `(1.20 $) Баланс DeepSeek: один доллар двадцать центов, доступен`.
- При исчерпании (положительных остатков нет): `(0.00 $ / 0.00 ¥) Баланс DeepSeek: ноль долларов, баланс исчерпан`
  (если в ответе есть нулевая запись CNY; при одном нулевом USD — `(0.00 $)`).

## Как считается долларовый итог

`summarize_balances(infos, rate)` проходит по всем словарям `balance_infos`:

1. **USD:** все ненулевые остатки `total_balance` учитываются как есть, в том числе
   отрицательные (долг уменьшает итог).
2. **CNY:** суммируются только **положительные** остатки (`total_balance > 0`); эта же
   точная сумма без пересчёта попадает в скобки как `CNY ¥`.
3. **Долларовый итог:**
   `total_usd = сумма_ненулевых_USD + сумма_положительных_CNY × rate`,
   где `rate` — сколько USD стоит 1 CNY.
4. Итог округляется до двух знаков; именно округлённое значение идёт и в цифры,
   и в слова (`money_words(total_usd, "USD")`). Поэтому плашка и голос всегда согласованы.
5. Другие валюты (не USD и не CNY) в расчёт и вывод не входят. Валюты не смешиваются
   «в лоб»: юани сначала переводятся в доллары по курсу, а точные юани остаются отдельно.

Примеры при условном курсе `1 CNY = 0.137756 USD`:

| `balance_infos` | Строка вывода |
|---|---|
| `USD 0.00`, `CNY 27.73` | `(3.82 $ / 27.73 ¥) Баланс DeepSeek: три доллара восемьдесят два цента, доступен` |
| `USD 1.20`, `CNY 27.73` | `(5.02 $ / 27.73 ¥) Баланс DeepSeek: пять долларов два цента, доступен` |
| `USD -0.01`, `CNY 27.73` | `(3.81 $ / 27.73 ¥) Баланс DeepSeek: три доллара восемьдесят один цент, доступен` |
| `USD 1.20` | `(1.20 $) Баланс DeepSeek: один доллар двадцать центов, доступен` |
| `USD 0.00`, `CNY 0.00` | `(0.00 $ / 0.00 ¥) Баланс DeepSeek: ноль долларов, баланс исчерпан` |

Числа в таблице вымышленные; фактический долларовый итог зависит от текущего курса.
При текущем кэше ЦБ на 24.12.2026 `1 CNY = 0.14894038 USD`, поэтому 27.73 CNY дадут
около 4.13 USD.

## Курс CNY/USD: кэш, ЦБ РФ и резерв

Параметры в начале `balance.py`:

| Константа | Значение | Смысл |
|---|---:|---|
| `RATE_URL` | `https://www.cbr.ru/scripts/XML_daily.asp` | открытый ежедневный XML ЦБ РФ |
| `RATE_CACHE_TTL` | `6 * 60 * 60` (6 часов) | как долго свежий кэш используется без сети |
| `RATE_TIMEOUT` | `15` с | таймаут запроса курса |
| `FALLBACK_CNY_USD` | `0.149` | резервный курс: ≈ 0.149 USD за 1 CNY |
| `RATE_CACHE` | `SiaTaskRun\cache\cny_usd_rate.json` | файл кэша курса (не секрет) |

### Как выбирается курс — `get_cny_usd_rate()`

1. `read_rate_cache()` читает `cache\cny_usd_rate.json`. Если кэш не старше 6 часов,
   его значение возвращается сразу, без сетевого запроса.
2. Иначе вызывается `fetch_cbr_cny_usd()`: GET XML ЦБ РФ, разбор `Valute` для `USD` и `CNY`,
   учёт `Nominal` (рублей за единицу = `Value / Nominal`). Курс:
   `rate = руб_за_1_CNY / руб_за_1_USD` (сколько USD за 1 CNY).
   Проверяется правдоподобность `0.01 < rate < 1`; при отсутствии валют или ошибке разбора
   выбрасывается исключение.
3. Успешный курс сохраняется в `cache\cny_usd_rate.json` функцией `write_rate_cache()`:
   `{"pair": "CNY/USD", "rate": ..., "source": "https://www.cbr.ru/scripts/XML_daily.asp", "fetched_at": <unix>}`.
   Запись идёт через `.tmp` + `os.replace`; ошибка записи не ломает вывод баланса.
4. Если ЦБ недоступен или ответ некорректен:
   - есть старый кэш → используется он (сколь угодно давний, но реальный);
   - кэша нет → `FALLBACK_CNY_USD = 0.149`.

Курс обновляется не чаще одного раза в 6 часов; ручное удаление файла кэша заставляет
следующий запуск снова запросить ЦБ. API DeepSeek и ЦБ РФ — два независимых запроса:
сбой курса не отменяет получение баланса, просто применяется кэш/резерв.

## Ключ DeepSeek и приватная папка

Рабочий ключ лежит здесь:

`C:\SiaGlobe\RELEASE-STORE\SiaTaskRun\_private\deepseek.key`

Рядом — `_private\polza.key` для соседнего `balance_polza.py`. Папка `_private` исключена
из `build.json → artifacts`, наследование ACL отключено; полный доступ оставлен только
текущему пользователю (`ElenaMe`), `SYSTEM` и группе `Администраторы`. Значения ключей
и фактические суммы в документации не приводятся.

Порядок поиска ключа (`key_candidates()` / `find_key()`):

1. абсолютный путь из `--key` — только он;
2. для относительного имени (`deepseek.key`):
   `SiaTaskRun\_private\имя` → текущая рабочая папка\имя → `scripts\имя` → `SiaTaskRun\имя`;
3. переменная окружения `DEEPSEEK_API_KEY` — если ни один файл не найден или все пусты.

SiaTaskRun передаёт `--key deepseek.key`. Если в корне рядом с EXE существует файл
с таким именем, SiaTaskRun до запуска скрипта заменяет аргумент на абсолютный путь к нему
(такой файл имел бы приоритет). Сейчас ключей в корне нет, поэтому аргумент передаётся
как есть, и `balance.py` находит `_private\deepseek.key` первым кандидатом.

Ключ читается только в память и уходит лишь в заголовке `Authorization: Bearer …` на
`api.deepseek.com` по HTTPS. Файл ключа — обычный текстовый (не зашифрованный), его
защищает ACL папки; SiaVault в этом скрипте не используется.

## HTTP-запрос баланса

```text
GET https://api.deepseek.com/user/balance
Authorization: Bearer <ключ>
```

- `urllib.request.urlopen(..., timeout=25)`; ответ — JSON в UTF-8.
- При `ssl.SSLError` `fetch()` повторяет запрос с `ssl._create_unverified_context()`
  (проверка сертификата отключается — особенность текущего кода; для переиспользования
  вне этого скрипта ветку лучше заменить корректной настройкой доверенных корней).
- Из ответа читаются `is_available` и список `balance_infos`; `granted_balance` и
  `topped_up_balance` не используются — берётся `total_balance`.

## Как это встроено в SiaTaskRun и озвучку

Дело `task_deepseek_balance` в `SiaTaskRun\tasks.json` (на момент проверки `enabled: false`):

```json
{
  "task_id": "task_deepseek_balance",
  "enabled": false,
  "timeout_seconds": 60,
  "toast_seconds": 5,
  "actions": [
    { "type": "tts", "text": "Баланс DeepSeek" },
    { "type": "notify", "message": "Баланс DeepSeek" },
    { "type": "python", "script_path": "scripts\\balance.py", "arguments": ["--key", "deepseek.key"] }
  ]
}
```

1. SiaTaskRun запускает `scripts\balance.py` на своём Python (`config.json → python`,
   затем `voice.python`, встроенный Python, `PATH`), в рабочей папке `scripts`, без окна,
   с `PYTHONIOENCODING=utf-8`, `PYTHONUTF8=1`, `PYTHONDONTWRITEBYTECODE=1`.
2. Скрипт печатает **одну строку** в `stdout`; таймаут процесса у дела 60 с (SiaTaskRun
   зажимает 5–600 с), внутри HTTP-таймаут DeepSeek — 25 с, курса — 15 с.
3. SiaTaskRun берёт последнюю непустую строку `stdout` (обрезает до 300 символов),
   пишет её в журнал и показывает на плашке 5 с с заголовком «Баланс DeepSeek».
4. `VoiceText()` снимает ведущую группу `(…)`, поэтому Silero произносит только:
   `Баланс DeepSeek: три доллара восемьдесят два цента, доступен` — исключительно USD
   и центы через `ru_num.py`; никаких «юаней» и «фэней» в голосовой части нет.
5. Код возврата процесса SiaTaskRun не проверяет; ошибки скрипт печатает в `stdout`,
   поэтому они тоже могут попасть на плашку/в голос. `stderr` игнорируется.
   При таймауте возвращается пустой результат — SiaTaskRun использует запасной текст
   из действий `tts`/`notify`.

### Форматирование денег

- `money_digits(amount, currency)` → `"3.82 $"`, `"27.73 ¥"` (ровно два знака; знаки
  `USD → $`, `CNY → ¥`, `EUR → €`, иначе код валюты). В скобках USD-итог стоит первым,
  точные юани — вторым через ` / `. Если сумма не разобралась — элемент опускается.
- `money_words(amount, currency)` вызывает `ru_num.money(amount, currency)`; в основном
  выводе теперь используется **только `USD`**: «три доллара восемьдесят два цента»,
  «пять долларов два цента», «ноль долларов». `ru_num.py` по-прежнему умеет и CNY
  («двадцать восемь юаней семьдесят фэней»), но для голоса баланса DeepSeek вызывается
  лишь долларовая ветка. Если `ru_num.py` недоступен, есть упрощённый запасной вариант
  чисел словами (полный корректный русский род/числительные обеспечивает именно `ru_num.py`).

## Ошибки и коды возврата

| Ситуация | Строка stdout | Код |
|---|---|---:|
| Успешный ответ | `(3.82 $ / 27.73 ¥) Баланс DeepSeek: три доллара восемьдесят два цента, доступен` | `0` |
| Положительный баланс, но `is_available: false` | та же строка, но `недоступен` | `0` |
| Все остатки нулевые (есть CNY) | `(0.00 $ / 0.00 ¥) Баланс DeepSeek: ноль долларов, баланс исчерпан` | `0` |
| Ключ не найден | `Баланс DeepSeek: ключ не найден (<значение --key>)` | `1` |
| Исключение запроса/JSON, включая HTTP 401/403/5xx | `Баланс DeepSeek: не удалось получить (<тип исключения>)`, например `HTTPError`; HTTP-статус не печатается | `1` |
| Пустой `balance_infos` или нет словарей | `Баланс DeepSeek: пусто` | `1` |
| Неверный аргумент командной строки | ошибка argparse в `stderr` | `2` |

Ошибка получения курса сама по себе **не является ошибкой скрипта**: используются старый
кэш или резервный коэффициент, затем баланс всё равно запрашивается у DeepSeek.

## Запуск вручную

```powershell
# из папки C:\SiaGlobe\RELEASE-STORE\SiaTaskRun
$py = (Get-Content .\config.json -Raw -Encoding UTF8 | ConvertFrom-Json).python
& $py .\scripts\balance.py --key deepseek.key
```

Безопасная проверка ветки «ключ не найден» (рабочий ключ не нужен):

```powershell
& $py .\scripts\balance.py --key .\нет-такого-ключа.key
# Баланс DeepSeek: ключ не найден (.\нет-такого-ключа.key), exit code 1
```

При ручном запуске на экран выводится реальный баланс — не публикуйте эту строку.

## Ограничения и замечания

- Поддерживаются только USD и CNY; положительные CNY переводятся в USD, ненулевые USD
  учитываются со знаком. Прочие валюты, если появятся, не учитываются.
- Отрицательный CNY не пересчитывается и не показывается; отрицательный USD уменьшает
  долларовый итог. Если положительных счетов нет, статус — `баланс исчерпан`.
- Округление USD — до двух знаков (`round`), сумма в словах строится из того же значения.
- Курс ЦБ РФ — официальный ежедневный; это не биржевой курс в реальном времени.
  Кэш живёт 6 часов; при недоступности ЦБ берётся устаревший кэш (если был) или 0.149.
- Ветка `ssl._create_unverified_context()` в запросе баланса отключает проверку
  сертификата после `ssl.SSLError`; запрос курса её не использует.
- Скрипт не логирует ключ и не выводит тело ответа API; единственный вывод — одна строка
  баланса/ошибки в stdout (диагностика argparse — в stderr).
- `_private` защищена ACL, но файлы ключей не зашифрованы; не публикуйте `_private` и
  `deepseek.key`, не прикладывайте к релизам и скриншотам.

## Другие балансы SiaTaskRun

Рядом лежит `balance_polza.py` — баланс Polza.ai. Он устроен по той же схеме
(ключ → HTTPS GET → текст в stdout), обращается к `https://polza.ai/api/v2/balance`,
по умолчанию ищет `polza.key` (сначала в `_private`), переменную `POLZA_API_KEY`,
в ответе использует `amount` и `available` в рублях. Общий помощник — `ru_num.py`.

## Полный исходный код `balance.py`

```python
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
```
