
# Architecture (MVP)
- Abstractions: IPlugin/IPriceProvider
- Host: Manifest→Verify(ECDSA/SHA256)→ALC Load→SelfTest→Swap
- Plugins: Sample.US, Sample.CN
- Tooling: sign (sha256 + ECDSA, manifest update)
- TrustStore: truststore/{kid}.pem
