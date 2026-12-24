FROM ubuntu:24.04
RUN apt-get update \
 && apt-get install -y --no-install-recommends ffmpeg python3 \
 && rm -rf /var/lib/apt/lists/*
COPY extractor.py /opt/fan-moderation/extractor.py
COPY test_extractor.py /opt/fan-moderation/test_extractor.py
USER 65532:65532
WORKDIR /tmp
ENTRYPOINT ["/usr/bin/python3", "-I", "-B", "/opt/fan-moderation/extractor.py"]
