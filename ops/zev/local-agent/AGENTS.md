# Project Rules
- ZERO external AI APIs (no OpenAI, Anthropic, or cloud LLM SDKs).
- Use local Ollama (`http://localhost:11434/api/chat`) via standard `requests` or `httpx`.
- Language: Python 3.11+.
- Every tool must be explicitly registered in `tools/registry.py`.
- Self-evolution rule: The agent may write new code into `proposals/` and run `pytest`, but may NEVER overwrite `agent/` directly without human git merge.
