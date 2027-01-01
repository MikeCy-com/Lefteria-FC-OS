import re
import unicodedata
from decimal import Decimal, localcontext


def calculate(question):
    """Recognize only a complete binary calculation, never evaluate code."""
    text = ''.join(c for c in unicodedata.normalize("NFD", question.lower())
                   if not unicodedata.combining(c)).strip(" .;!?")
    text = re.sub(r"^(?:ποσο (?:κανει|ειναι)|what is|calculate|υπολογισε) +", "", text)
    words = "μηδεν ενα δυο τρια τεσσερα πεντε εξι επτα οκτω εννεα δεκα εντεκα δωδεκα".split()
    numbers = {word: str(n) for n, word in enumerate(words)}
    numbers.update({"εφτα": "7", "οχτω": "8", "εννια": "9", "μια": "1"})
    text = " ".join(numbers.get(word, word) for word in text.split()).replace(",", ".")
    number = r"(-?[0-9]{1,9}(?:\.[0-9]{1,6})?)"
    parts = re.fullmatch(number + r" *(συν|μειον|επι|δια|plus|minus|times|divided by|[+*/×÷-]) *" + number, text)
    if not parts:
        return None
    a, op, b = parts.groups()
    x, y = Decimal(a), Decimal(b)
    with localcontext() as ctx:
        ctx.prec = 32
        if op in ("+", "συν", "plus"):
            result = x + y
        elif op in ("-", "μειον", "minus"):
            result = x - y
        elif op in ("×", "*", "επι", "times"):
            result = x * y
        elif not y:
            return "undefined"
        else:
            result = round(x / y, 8)
    return format(result.normalize(), "f")
