# Published multi-platform index verified with docker buildx imagetools inspect on
# 2026-10-27. The release's v26.10.0 tag was NOT present in this registry.
ARG OSRM_IMAGE=ghcr.io/project-osrm/osrm-backend@sha256:55dbfd47d984c2cacd64e32901b4321c86b5ec761438e69aa053dc78698a786f
FROM ${OSRM_IMAGE} AS runtime
USER root
RUN apt-get update && apt-get install -y --no-install-recommends curl ca-certificates && rm -rf /var/lib/apt/lists/*
COPY runtime-entrypoint.sh /usr/local/bin/podorozi-routing
COPY acceptance.sh /usr/local/bin/routing-acceptance
RUN chmod 755 /usr/local/bin/podorozi-routing /usr/local/bin/routing-acceptance
USER 65534:65534
ENTRYPOINT ["/usr/local/bin/podorozi-routing"]

FROM runtime AS prepare
USER root
RUN apt-get update && apt-get install -y --no-install-recommends osmium-tool time && rm -rf /var/lib/apt/lists/*
COPY prepare-stage.sh acceptance.sh /opt/podorozi/
RUN chmod 755 /opt/podorozi/*.sh
ENTRYPOINT []
