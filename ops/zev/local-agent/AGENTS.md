# Project Rules
- ZERO external AI APIs (no OpenAI, Anthropic, or cloud LLM SDKs).
- Use the private native llama.cpp server (`http://localhost:8080/v1/chat/completions` for maintenance, `http://zev-inference:8080/v1/chat/completions` in Compose) via standard `requests`. Never add a model manager or external inference fallback.
- Automatic work must pass the shared idle/resource admission policy and its cancellation checkpoints. Explicit user work remains available without the automatic-work gate.
- Language: Python 3.11+.
- Every tool must be explicitly registered in `tools/registry.py`.
- Self-evolution rule: The agent may write new code into `proposals/` and run `pytest`, but may NEVER overwrite `agent/` directly without human git merge.
