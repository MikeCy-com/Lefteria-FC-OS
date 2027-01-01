import base64, io, json, time, wave
import numpy as np
from urllib.request import Request, urlopen
def call(op, **payload):
    t = time.monotonic()
    body = json.dumps(dict(language="el-GR", **payload)).encode()
    req = Request("http://127.0.0.1:8090/" + op, body, {"Content-Type": "application/json"})
    with urlopen(req, timeout=82) as response:
        result = json.load(response)
    print(op, round(time.monotonic() - t, 2), result.get("text", "WAV"), flush=True)
    return result
audio = call("speak", text="Καλημέρα, τι κάνεις σήμερα;")["audio"]
with wave.open(io.BytesIO(base64.b64decode(audio)), "rb") as wav:
    x = np.frombuffer(wav.readframes(wav.getnframes()), dtype="<i2")
    y = np.interp(np.arange(0, len(x), wav.getframerate()/16000), np.arange(len(x)), x)
transcript = call("transcribe", audio=base64.b64encode(y.astype("<i2").tobytes()).decode())["text"]
assert transcript
reply = call("answer", text="Ποια είναι η πρωτεύουσα της Γαλλίας;")["text"]
assert reply
call("speak", text=reply)
