# Infrastructure

`docker-compose.yml` là cấu hình dev/bootstrap. Trước production cần bổ sung TLS/reverse proxy,
secret manager, backup/restore, resource limits, health/readiness probes, logging/metrics,
network segmentation và quy trình migration có kiểm soát.
