# -*- coding: utf-8 -*-
"""Русские числа словами — для озвучки Silero.

Зачем: Silero читает цифру «1» как «одно», и получается «двадцать одно доллар».
Нам нужно «двадцать один доллар», «одна копейка», «две тысячи рублей».
Поэтому числа превращаем в слова ДО озвучки и уже их отдаём голосу.

Модуль без внешних пакетов: только стандартная библиотека Python.
"""

# Единицы: мужской и женский род (для «один доллар» и «одна копейка»).
_UNITS = {
    0: ("ноль", "ноль"),
    1: ("один", "одна"),
    2: ("два", "две"),
    3: ("три", "три"),
    4: ("четыре", "четыре"),
    5: ("пять", "пять"),
    6: ("шесть", "шесть"),
    7: ("семь", "семь"),
    8: ("восемь", "восемь"),
    9: ("девять", "девять"),
}

_TEENS = {
    10: "десять",
    11: "одиннадцать",
    12: "двенадцать",
    13: "тринадцать",
    14: "четырнадцать",
    15: "пятнадцать",
    16: "шестнадцать",
    17: "семнадцать",
    18: "восемнадцать",
    19: "девятнадцать",
}

_TENS = {
    2: "двадцать",
    3: "тридцать",
    4: "сорок",
    5: "пятьдесят",
    6: "шестьдесят",
    7: "семьдесят",
    8: "восемьдесят",
    9: "девяносто",
}

_HUNDREDS = {
    1: "сто",
    2: "двести",
    3: "триста",
    4: "четыреста",
    5: "пятьсот",
    6: "шестьсот",
    7: "семьсот",
    8: "восемьсот",
    9: "девятьсот",
}

# Разряды: (формы слова, женский род?)
_SCALES = (
    (("", "", ""), False),                                    # единицы
    (("тысяча", "тысячи", "тысяч"), True),                    # тысячи — женский род
    (("миллион", "миллиона", "миллионов"), False),
    (("миллиард", "миллиарда", "миллиардов"), False),
    (("триллион", "триллиона", "триллионов"), False),
)


def plural(n, forms):
    """Русское склонение существительного: (один, два, много)."""
    n = abs(int(n)) % 100

    if 11 <= n <= 19:
        return forms[2]

    last = n % 10

    if last == 1:
        return forms[0]
    if 2 <= last <= 4:
        return forms[1]
    return forms[2]


def _triad(n, feminine):
    """Число от 1 до 999 словами."""
    words = []

    hundreds = n // 100
    if hundreds:
        words.append(_HUNDREDS[hundreds])

    rest = n % 100

    if 10 <= rest <= 19:
        words.append(_TEENS[rest])
        return words

    tens = rest // 10
    if tens >= 2:
        words.append(_TENS[tens])

    unit = rest % 10
    if unit:
        words.append(_UNITS[unit][1 if feminine else 0])

    return words


def to_words(number, feminine=False):
    """Целое число словами: 21 -> «двадцать один», 2000 -> «две тысячи»."""
    number = int(number)

    if number == 0:
        return "ноль"

    if number < 0:
        return "минус " + to_words(-number, feminine)

    groups = []
    rest = number
    scale = 0

    while rest > 0 and scale < len(_SCALES):
        part = rest % 1000

        if part:
            names, is_female = _SCALES[scale]

            # Род последней группы задаёт само число: «одна копейка», «один рубль».
            if scale == 0 and feminine:
                is_female = True

            words = _triad(part, is_female)

            if scale > 0:
                words.append(plural(part, names))

            groups.insert(0, " ".join(words))

        rest //= 1000
        scale += 1

    if rest > 0:
        groups.insert(0, to_words(rest))

    text = " ".join(groups)

    # «одна тысяча» — да, но «один миллион» — тоже верно; женский род нужен
    # только самому числу без разрядов (например, «одна копейка»).
    if feminine and number < 1000:
        return text

    return text


# Валюты: формы основной и мелкой части + род мелкой части (женский у копейки).
_CURRENCIES = {
    "USD": (("доллар", "доллара", "долларов"), ("цент", "цента", "центов"), False),
    "EUR": (("евро", "евро", "евро"), ("цент", "цента", "центов"), False),
    "RUB": (("рубль", "рубля", "рублей"), ("копейка", "копейки", "копеек"), True),
    "CNY": (("юань", "юаня", "юаней"), ("фэнь", "фэня", "фэней"), False),
}


def money(amount, currency="USD"):
    """0.47 -> «ноль долларов сорок семь центов»; 21.0 -> «двадцать один доллар».

    Голос читает слова правильно: мужской род у «доллар», женский у «копейка».
    """
    try:
        value = float(str(amount).replace(",", "."))
    except (TypeError, ValueError):
        return str(amount)

    major_forms, minor_forms, minor_female = _CURRENCIES.get(
        (currency or "USD").upper(),
        _CURRENCIES["USD"],
    )

    total = int(round(abs(value) * 100))
    major, minor = divmod(total, 100)

    parts = ["%s %s" % (to_words(major), plural(major, major_forms))]

    if minor:
        parts.append("%s %s" % (to_words(minor, feminine=minor_female), plural(minor, minor_forms)))

    text = " ".join(parts)

    return ("минус " + text) if value < 0 else text
