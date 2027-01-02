"""Local public-question recognizer and bounded private socket client.

The relay accepts only a language and a versioned catalog ID. There is no
free-text escape hatch. Change VERSION whenever a question changes meaning.
"""
import os
import socket
import stat
import struct
import time
import unicodedata

VERSION = "v1"
MODEL = "gpt-6.3-astra"
SOCKET = "/run/zev-astra/answers.sock"
VOICE_UID = 65534
RELAY_UID = 65533

# The third and fourth fields are local recognition aliases only.
_TOPICS = (
    ("offside", "the offside rule in football", "offside|offside in football|offside rule|football offside", "οφσάιντ|οφ σάιντ|κανόνας του οφσάιντ"),
    ("pressing", "pressing in football", "pressing|pressing in football", "πρέσινγκ|πίεση στο ποδόσφαιρο"),
    ("counterpress", "counter-pressing in football", "counter pressing|counterpressing|gegenpressing", "αντιπίεση|άμεση ανάκτηση"),
    ("zonal", "zonal marking in football", "zonal marking", "άμυνα ζώνης|κάλυψη χώρου"),
    ("transition", "attacking and defensive transitions in football", "transition in football|football transitions", "μετάβαση στο ποδόσφαιρο|μεταβάσεις στο ποδόσφαιρο"),
    ("var", "the video assistant referee in football", "var|var in football", "βαρ"),
    ("tactics", "football tactics", "football tactics|soccer tactics", "τακτική στο ποδόσφαιρο"),
    ("possession", "possession football", "possession football|possession in football", "κατοχή μπάλας"),
    ("rondo", "a football rondo", "rondo|rondo drill", "ρόντο|κορόιδο στο ποδόσφαιρο"),
    ("scanning", "scanning before receiving the ball in football", "scanning|scanning in football", "σκανάρισμα|σκανάρισμα στο ποδόσφαιρο"),
    ("passing", "accurate passing in football", "passing|football passing|passing in football", "πάσα|πάσες|μεταβίβαση μπάλας"),
    ("dribbling", "football dribbling", "dribbling|dribbling in football", "ντρίμπλα|ντρίπλα"),
    ("touch", "first touch in football", "first touch|first touch in football", "πρώτη επαφή|πρώτη επαφή με την μπάλα"),
    ("finishing", "finishing in football", "finishing|shooting in football|finishing in football", "τελείωμα|τελειώματα|σουτ στο ποδόσφαιρο"),
    ("goalkeeping", "football goalkeeping", "goalkeeping|goalkeeper training", "προπόνηση τερματοφυλάκων"),
    ("defending", "defending in football", "defending|defending in football", "άμυνα στο ποδόσφαιρο"),
    ("control", "football ball control", "ball control", "έλεγχος μπάλας|κοντρόλ"),
    ("positioning", "football positioning", "positioning in football|football positioning", "τοποθέτηση στο ποδόσφαιρο"),
    ("seo", "search engine optimization", "seo|search engine optimization", "βελτιστοποίηση μηχανών αναζήτησης"),
    ("marketing", "digital marketing", "digital marketing", "ψηφιακό μάρκετινγκ"),
    ("content", "content marketing", "content marketing", "μάρκετινγκ περιεχομένου"),
    ("social", "social media marketing", "social media marketing", "μάρκετινγκ στα κοινωνικά δίκτυα"),
    ("async", "asynchronous programming", "async programming|asynchronous programming|async await", "ασύγχρονος προγραμματισμός"),
    ("caching", "caching in software", "caching|cache|web caching", "προσωρινή αποθήκευση|κρυφή μνήμη"),
    ("database", "a relational database", "database|relational database", "βάση δεδομένων|σχεσιακή βάση δεδομένων"),
    ("postgres", "PostgreSQL", "postgresql|postgres", "ποστγκρες"),
    ("indexes", "database indexing", "database index|database indexing|database indexes", "ευρετήρια βάσεων δεδομένων"),
    ("rollback", "a software deployment rollback", "software rollback|deployment rollback", "επαναφορά έκδοσης"),
    ("docker", "Docker containers", "docker|docker container|docker containers", "ντόκερ"),
    ("api", "a web API", "api|web api|rest api", "διεπαφή προγραμματισμού εφαρμογών"),
    ("python", "Python programming", "python programming|python", "προγραμματισμός σε python"),
    ("ai", "artificial intelligence", "ai|artificial intelligence", "τεχνητή νοημοσύνη"),
    ("ml", "machine learning", "machine learning", "μηχανική μάθηση"),
    ("llm", "large language models", "llm|large language model|large language models", "γλωσσικό μοντέλο|μεγάλα γλωσσικά μοντέλα"),
    ("neural", "neural networks", "neural network|neural networks", "νευρωνικό δίκτυο|νευρωνικά δίκτυα"),
    ("internet", "the internet", "internet", "διαδίκτυο|ίντερνετ"),
    ("gravity", "gravity", "gravity", "βαρύτητα"),
    ("solar", "the solar system", "solar system", "ηλιακό σύστημα"),
    ("photosynthesis", "photosynthesis", "photosynthesis", "φωτοσύνθεση"),
    ("light", "the refraction of light", "refraction|refraction of light", "διάθλαση του φωτός|διάθλαση"),
    ("water", "the water cycle", "water cycle", "κύκλος του νερού"),
    ("rainbow", "how a rainbow forms and why its colours separate", "rainbow|rainbows", "ουράνιο τόξο"),
    ("rain", "how rain forms in the water cycle", "rain|rainfall", "βροχή"),
    ("eclipse", "solar eclipses", "solar eclipse", "έκλειψη ηλίου"),
    ("energy", "renewable energy", "renewable energy", "ανανεώσιμη ενέργεια"),
)
_PRACTICE = frozenset("passing dribbling touch finishing goalkeeping control positioning defending scanning pressing possession".split())
_QUESTIONS = {
    "sky": ("Why does the sky look blue?", "why is the sky blue|why does the sky look blue", "γιατί είναι μπλε ο ουρανός|γιατί ο ουρανός είναι μπλε"),
    "seasons": ("What causes the seasons on Earth?", "why do we have seasons|what causes the seasons", "γιατί έχουμε εποχές|πώς δημιουργούνται οι εποχές"),
    "moon": ("What causes the phases of the Moon?", "why does the moon change shape|what causes the phases of the moon", "γιατί το φεγγάρι αλλάζει σχήμα|γιατί αλλάζει σχήμα το φεγγάρι"),
    "seo_tips": ("How can a small public website improve its SEO?", "how can i improve seo|how to improve seo|how do i improve seo", "πώς να βελτιώσω το seo|πώς μπορώ να βελτιώσω το seo"),
    "speed": ("How can a website load faster?", "how to speed up a website|how can a website load faster|how do i speed up a website", "πώς να κάνω μια ιστοσελίδα πιο γρήγορη"),
    "strategy": ("Suggest a marketing strategy for a generic football club.", "suggest a marketing strategy for a football club|how to promote a football club", "πώς να προωθήσω έναν ποδοσφαιρικό σύλλογο"),
}
PROMPTS = {key: value[0] for key, value in _QUESTIONS.items()}
for _key, _topic, _, _ in _TOPICS:
    PROMPTS[_key] = "Explain " + _topic + " with one example."
    if _key in _PRACTICE:
        PROMPTS["practice_" + _key] = "Give one simple football drill to improve " + _topic + ". Include setup, steps and a success measure."


def _normal(text):
    return " ".join("".join(c for c in unicodedata.normalize("NFD", text.casefold())
                           if not unicodedata.combining(c)).split())


def _units(text):
    return len(text.encode("utf-16-le")) // 2


def classify(text, lang):
    """Only allow the short follow-up envelope after another public topic.

    The label is a display hint, never a credential. Both questions must
    independently match. Only the current catalog key can leave this process.
    """
    if text.startswith("Previous: "):
        if (text.count("Previous: ") != 1 or text.count("Now: ") != 1 or text.count(" / ") != 1
                or text.count("\nNow: ") != 1):
            return None
        previous, text = text[10:].split("\nNow: ")
        question, _, reply = previous.partition(" / ")
        # privatePrompt clips questions at 100 UTF-16 units. Never rely on a possibly clipped name.
        if (_units(question) >= 100 or not 1 <= _units(reply) <= 160 or not reply.isprintable()
                or not any(reply.startswith(label) and reply[len(label):].strip()
                           for label in ("Astra · ", "Astra from memory · ", "Astra από μνήμη · "))
                or not (_standalone(question, "en") or _standalone(question, "el"))):
            return None
    return _standalone(text, lang)


def _standalone(text, lang):
    if lang not in ("en", "el") or not 1 <= _units(text) <= 180 or not text.isprintable():
        return None
    words = _normal(text.rstrip("?.;! "))
    for name in ("zev, ", "zev ", "ζεβ, ", "ζεβ "):
        if words.startswith(name):
            words = words[len(name):]
            break
    greek = lang == "el"
    for key, (_, en, el) in _QUESTIONS.items():
        if words in _normal(el if greek else en).split("|"):
            return key
    if words in (("γιατι βρεχει", "πωσ δημιουργειται η βροχη") if greek else
                 ("why does it rain", "how does rain form", "what causes rain")):
        return "rain"
    explain = (("τι ειναι ", "εξηγησε ", "εξηγησε μου ", "πωσ λειτουργει ", "πωσ δημιουργειται ") if greek else
               ("what is ", "what are ", "what's ", "explain ", "tell me about ", "how does ", "how do "))
    practice = (("πωσ να βελτιωσω ", "πωσ μπορω να βελτιωσω ", "δωσε μου μια ασκηση για ", "ασκηση για ") if greek else
                ("how do i improve ", "how to improve ", "how can i improve ", "give me a drill for ", "suggest a drill for "))
    for prefix in practice + explain:
        if not words.startswith(prefix):
            continue
        subject = words[len(prefix):]
        if prefix in ("how does ", "how do "):
            if subject.endswith(" form") and subject[:-5] in ("a rainbow", "rainbows"):
                return "rainbow"
            if not subject.endswith(" work"):
                return None
            subject = subject[:-5]
        for article in (("το ", "τα ", "ο ", "η ", "οι ", "τη ", "την ", "τον ", "τισ ", "μια ", "ενα ") if greek else
                        ("the ", "an ", "a ", "my ") if prefix in practice else ("the ", "an ", "a ")):
            if subject.startswith(article):
                subject = subject[len(article):]
                break
        for key, _, en, el in _TOPICS:
            if subject in _normal(el if greek else en).split("|"):
                if prefix in practice:
                    return "practice_" + key if key in _PRACTICE else None
                return key
    return None


def peer_uid(conn):
    return struct.unpack("3i", conn.getsockopt(socket.SOL_SOCKET, socket.SO_PEERCRED, 12))[1]


def safe_answer(text):
    return (isinstance(text, str) and text == text.strip() and text.isprintable()
            and 1 <= _units(text) <= 730
            and not any(mark in text.lower() for mark in ("<", ">", "://", "www.", "\x60", "mailto:")))


def lookup(text, lang, deadline, cancelled):
    key = classify(text, lang)
    if not key or not hasattr(socket, "SO_PEERCRED") or cancelled() or time.monotonic() >= deadline:
        return None
    deadline = min(deadline, time.monotonic() + 14)
    info = os.lstat(SOCKET)
    if not stat.S_ISSOCK(info.st_mode) or info.st_uid != RELAY_UID or stat.S_IMODE(info.st_mode) != 0o660:
        return None
    with socket.socket(socket.AF_UNIX, socket.SOCK_STREAM) as conn:
        conn.settimeout(0.5)
        conn.connect(SOCKET)
        if peer_uid(conn) != RELAY_UID or cancelled() or time.monotonic() >= deadline:
            return None
        conn.sendall(f"{VERSION} {lang} {key}\n".encode("ascii"))
        data = bytearray()
        while len(data) <= 3072:
            remaining = deadline - time.monotonic()
            if remaining <= 0 or cancelled():
                return None
            conn.settimeout(min(0.25, remaining))
            try:
                chunk = conn.recv(3073 - len(data))
            except TimeoutError:
                continue
            if not chunk:
                break
            data.extend(chunk)
    if not data.endswith(b"\n") or len(data) > 3072 or cancelled() or time.monotonic() >= deadline:
        return None
    source, _, answer = data[:-1].decode("utf-8").partition("\n")
    if source not in ("fresh", "memory") or not safe_answer(answer):
        return None
    label = ("Astra" if source == "fresh" else ("Astra από μνήμη" if lang == "el" else "Astra from memory"))
    return label + " · " + answer
