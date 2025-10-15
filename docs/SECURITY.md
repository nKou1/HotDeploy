
# Security
- Detached signature: ECDSA-P256 (public key PEM in truststore)
- SHA-256 content hash (hex; allow prefix 'sha256:')
- Revocation/rotation by `kid` (file name = kid + .pem)
- Demo key is included for local testing only.
