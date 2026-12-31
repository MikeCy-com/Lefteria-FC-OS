FROM python:3.12-slim
WORKDIR /opt/footvers-reconstruction
COPY requirements.txt ./
RUN python -m pip install --no-cache-dir --only-binary=:all: -r requirements.txt
COPY worker.py geometry.py ./
USER 65532:65532
ENTRYPOINT ["python", "-I", "-B", "worker.py"]
CMD ["--once"]
