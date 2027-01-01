# Testing only · Europe PMC

The existing ZEV research adapter constructs five fixed public bibliographic queries. The optional relay forwards TLS only to www.ebi.ac.uk on port 443. The API validates the server certificate. No voice, private discussion, session, user identifier or custom query is included. The relay has its own outbound Docker network. Keep the API, database and model on their existing isolated networks.

On the authorized preview host verify that `lefteria-os-preview_zev_pmc` is internal. Copy these files into a dedicated operator directory with a readable config. Run `docker compose config -q`, then `docker compose up -d`. Verify the Europe PMC TLS connection over the private PMC link, denial of a different SNI and absence of published ports. Enable PREVIEW_ZEV_RESEARCH_ENABLED and PREVIEW_ZEV_RESEARCH_RELAY together in the reviewed preview release. Existing account and daily caps apply. A citation requires explicit import and review before it becomes approved knowledge. Do not enable the background research scheduler by default.

To disable, set both flags false, recreate the preview API through the deployment procedure and run `docker compose down` in the operator directory. Retain the research history.
