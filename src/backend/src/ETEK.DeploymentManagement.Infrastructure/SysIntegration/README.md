# SYS integration adapter

Only verified, endpoint-specific read operations belong here.
- No arbitrary URL proxy.
- No POST/PUT/PATCH/DELETE operation unless SYS owner confirms it is a read/search endpoint and the adapter method explicitly models that read.
- Do not assume `/token` password-grant workflow is approved.
- Keep credentials in server-side secret configuration.
- Store sanitized response fixtures only.
