FROM ubuntu:24.04
RUN apt-get update \
 && apt-get install -y --no-install-recommends ffmpeg python3 \
 && rm -rf /var/lib/apt/lists/*
COPY processor.py /opt/fan-video/processor.py
COPY test_processor.py /opt/fan-video/test_processor.py
USER 65532:65532
WORKDIR /tmp
ENTRYPOINT ["/usr/bin/python3", "-I", "-B", "/opt/fan-video/processor.py"]
