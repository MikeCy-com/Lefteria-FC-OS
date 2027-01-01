"""Private, stateless speech and chat. Only the authenticated API is exposed at the edge."""
import base64
import io
import json
import wave
from http.server import BaseHTTPRequestHandler, HTTPServer
from urllib.request import Request, urlopen

import numpy as np
from faster_whisper import WhisperModel
from piper_tts import PiperVoice
from arithmetic import calculate

recognizer = WhisperModel("/models/asr", device="cpu", compute_type="int8",
                          cpu_threads=1, local_files_only=True)
voices = {lang: PiperVoice.load(f"/models/{lang}.onnx") for lang in ("el", "en")}


def answer(text, lang):
    number = calculate(text.split("\nNow: ")[-1])
    if number == "undefined":
        return {"text": "Δεν ορίζεται διαίρεση με το μηδέν." if lang == "el" else "Division by zero is undefined."}
    if number is not None:
        return {"text": ("Το αποτέλεσμα είναι " + number.replace(".", ",") if lang == "el"
                         else "The result is " + number) + "."}
    language = "Greek" if lang == "el" else "English"
    instructions = (
        f"You are ZEV, the assistant for Lefteria FC. Reply in {language} only. "
        "Use one or two short sentences, natural for speech. No markdown. "
        "You are the conversation part of a club app with separate verified tools. "
        "For concrete tools suggest 'check your backend code', 'task report', "
        "'research goalkeeping' or 'remember that'. Do not invent club facts or claim actions."
    )
    if lang == "el":
        instructions = (
            "Είσαι ο Ζεβ, βοηθός της Λευτεριάς FC. Απάντησε στην τελευταία ερώτηση με ακρίβεια, σε απλά ελληνικά. "
            "Μίλα φυσικά, σε μία ή δύο σύντομες προτάσεις, χωρίς μορφοποίηση. "
            "Τα εργαλεία της εφαρμογής εκτελούν χωριστά εντολές όπως «έλεγξε τον κώδικά σου», «αναφορά εργασιών» ή «να θυμάσαι». "
            "Μην ισχυρίζεσαι ότι εκτέλεσες ενέργειες."
        )
    body = {"messages": [{"role": "system", "content": instructions},
                         {"role": "user", "content": text}],
            "max_tokens": 96, "temperature": 0.1, "stream": False,
            "chat_template_kwargs": {"enable_thinking": False}}
    request = Request("http://model:8080/v1/chat/completions", json.dumps(body).encode(),
                      {"Content-Type": "application/json"})
    with urlopen(request, timeout=72) as response:
        result = json.loads(response.read(32768))["choices"][0]["message"]["content"].strip()
    if not result or "<think>" in result:
        raise ValueError()
    result = result.replace("**", "").strip()
    if not result.endswith((".", "!", ";", "?", "…")) and ". " in result:
        result = result.rsplit(". ", 1)[0] + "."
    return {"text": result[:700]}


def handle(path, data):
    lang = {"el-GR": "el", "en-US": "en"}[data["language"]]
    if path == "/transcribe":
        audio = base64.b64decode(data["audio"], validate=True)
        if not 0 < len(audio) <= 640000 or len(audio) % 2:
            raise ValueError()
        samples = np.frombuffer(audio, dtype="<i2").astype(np.float32) / 32768
        segments, _ = recognizer.transcribe(samples, language=lang, beam_size=1,
                                            temperature=0, condition_on_previous_text=False)
        text = " ".join(s.text.strip() for s in segments if s.no_speech_prob < 0.75).strip()
        if len(text) > 500:
            raise ValueError()
        return {"text": text}
    text = data["text"].strip()
    if not text or len(text) > 800:
        raise ValueError()
    if path == "/answer" and len(text) <= 500:
        return answer(text, lang)
    if path != "/speak":
        raise ValueError()
    output = io.BytesIO()
    with wave.open(output, "wb") as wav:
        voices[lang].synthesize_wav(text, wav)
    if not 44 < output.tell() <= 4000000:
        raise ValueError()
    return {"audio": base64.b64encode(output.getvalue()).decode()}


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def setup(self):
        super().setup()
        self.connection.settimeout(8)

    def do_POST(self):
        try:
            length = int(self.headers["Content-Length"])
            if not 0 < length <= 855000 or self.headers.get_content_type() != "application/json":
                raise ValueError()
            result = handle(self.path, json.loads(self.rfile.read(length)))
            body = json.dumps(result, ensure_ascii=False).encode()
        except Exception:
            self.send_error(503)
            return
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)


if __name__ == "__main__":
    HTTPServer(("0.0.0.0", 8090), Handler).serve_forever()
