# Security

TicketWatch handles logins to support sites, so security reports are very welcome.

- Please report vulnerabilities privately using GitHub's **"Report a vulnerability"** button (Security tab), not as a public issue.
- What TicketWatch stores and sends is described in the README under *Privacy and security*. If it ever does anything that section doesn't describe, that's a bug worth reporting.
- Release builds are produced by GitHub Actions from the tagged commit, with a SHA-256 checksum and a build-provenance attestation, so you can check a download wasn't tampered with:
  - `(Get-FileHash .\TicketWatch.exe).Hash` must match the checksum in the release notes
  - `gh attestation verify TicketWatch.exe -R richardy21uk/Ticket-Watch` checks it was built by this repository's workflow
