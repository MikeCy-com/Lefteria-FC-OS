FROM python:3.12-slim
WORKDIR /opt/zev
ENV PYTHONDONTWRITEBYTECODE=1
COPY requirements.txt .
RUN pip install --no-cache-dir --only-binary=:all: -r requirements.txt
COPY agent/__init__.py agent/brain.py agent/creation.py agent/cycle.py agent/self_review.py ./agent/
COPY agent/learning.py agent/journal.py agent/storage.py ./agent/
COPY agent/scheduling.py agent/load_signals.py agent/activity.py ./agent/
COPY agent/team.py agent/ranker.py agent/os_map.py agent/os-map.json ./agent/
COPY agent/meeting.py ./agent/
COPY tools/__init__.py tools/registry.py tools/research.py ./tools/
COPY tools/documentation.py tools/document_cache.py tools/astra_catalog.py ./tools/
COPY agent/kvm1.py ./agent/
COPY bridge.py repair_bridge.py native_smoke.py ./
RUN mkdir -m 700 proposals && chown 65534:65534 proposals
USER 65534:65534
CMD ["python", "bridge.py"]
