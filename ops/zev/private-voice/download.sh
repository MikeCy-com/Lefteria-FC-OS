#!/usr/bin/env bash
set -euo pipefail
test ! -e models
mkdir -p models/asr
get(){ curl --retry 2 -fsSL "https://huggingface.co/$1/resolve/$2/$3" -o "models/$4"; sha256sum "models/$4"; }
get unsloth/Qwen3.5-2B-GGUF f6d5376be1edb4d416d56da11e5397a961aca8ae Qwen3.5-2B-Q4_K_M.gguf chat.gguf
for f in config.json model.bin tokenizer.json vocabulary.txt; do get Systran/faster-whisper-small 536b0662742c02347bc0e980a01041f333bce120 "$f" "asr/$f";done
for ext in onnx onnx.json;do
 get rhasspy/piper-voices 8d2c956a41f53fda9e69322732b123196795ab29 "el/el_GR/rapunzelina/medium/el_GR-rapunzelina-medium.$ext" "el.$ext"
 get rhasspy/piper-voices 8d2c956a41f53fda9e69322732b123196795ab29 "en/en_US/ljspeech/medium/en_US-ljspeech-medium.$ext" "en.$ext"
done
sha256sum --strict -c - <<'SUMS'
aaf42c8b7c3cab2bf3d69c355048d4a0ee9973d48f16c731c0520ee914699223  models/chat.gguf
02d4d1ad78f26f6931672536b77034efdc55dbc827ce3cdbedec14fbf8d0288d  models/el.onnx
b612d17c62dd01b48ccfa9b0b11ab147ec50eb3802dd4f76e6a6838900b018c1  models/el.onnx.json
6f52a751e2349abe7a76735eb09dc1875298c77ea2342ffd2fef79ff81b87f22  models/en.onnx
141d612cc0a95ed7efc1ca936b845c2364967f2e9217c5dbfcf69fc4d6c65860  models/en.onnx.json
b55496ac7940a7ae47d2c01eab40edfd8701feec1229d9cce3b40014383fb828  models/asr/config.json
3e305921506d8872816023e4c273e75d2419fb89b24da97b4fe7bce14170d671  models/asr/model.bin
fb7b63191e9bb045082c79fd742a3106a12c99513ab30df4a0d47fa6cb6fd0ab  models/asr/tokenizer.json
34ce3fe1c5041027b3f8d42912270993f986dbc4bb34cf27f951e34a1e453913  models/asr/vocabulary.txt
SUMS
chmod 755 models models/asr
chmod 644 models/*.* models/asr/*
