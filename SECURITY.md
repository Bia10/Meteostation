# Security Policy

## Supported Branch

Security fixes are handled on `main` and released through the normal GitHub release workflow.

## Reporting a Vulnerability

If you discover a security vulnerability, please report it via
[GitHub's private vulnerability reporting](https://github.com/Bia10/Meteostation/security/advisories/new).

Do **not** open a public issue for security vulnerabilities.

## Runtime Security Notes

The web host sends restrictive security headers, including `script-src 'none'`. Management endpoints such as `/settings` and adapter POST actions are limited to loopback/private-network clients by default. Only enable `MeteoStation:Security:AllowPublicManagement` behind a trusted network boundary.
