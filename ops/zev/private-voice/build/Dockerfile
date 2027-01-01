FROM python:3.12-slim
ENV OMP_NUM_THREADS=1 OPENBLAS_NUM_THREADS=1 HF_HUB_OFFLINE=1 HF_HUB_DISABLE_TELEMETRY=1 PYTHONDONTWRITEBYTECODE=1
RUN pip install --no-cache-dir --only-binary=:all: faster-whisper==1.2.1 piper-tts==1.9.3
USER 65534:65534
CMD ["python", "/opt/worker.py"]
