FROM python:3.12-slim
WORKDIR /opt/zev
ENV PYTHONDONTWRITEBYTECODE=1
COPY requirements.txt .
RUN pip install --no-cache-dir --only-binary=:all: -r requirements.txt
COPY agent/__init__.py agent/brain.py ./agent/
COPY tools/__init__.py tools/registry.py tools/research.py ./tools/
COPY bridge.py .
USER 65534:65534
CMD ["python", "bridge.py"]
