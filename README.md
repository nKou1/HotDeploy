# Self-Verifying Hot Deployment (SVHD) — .NET 8 Minimal MVP

> 無停止・安全・型安全なホットデプロイを .NET で最小構成から実現  
> AssemblyLoadContext + ECDSA 署名検証 + 自己診断(SelfTest) によるアトミック切替

---

## 🚀 特長

| 機能 | 内容 |
|------|------|
| ✅ **無停止切替** | 新DLLを別ALCで読み込み→自己診断成功時のみアトミックに切替 |
| ✅ **安全性** | ECDSA-P256 + SHA-256 検証。改ざん・鍵不一致は拒否 |
| ✅ **型安全** | 反射はロード時1回のみ。以降は IPriceProvider 経由で型安全に呼び出し |
| ✅ **自己診断** | `SelfTest()` が false の場合は切替拒否 |
| ✅ **モジュール検証** | TrustStore 内の公開鍵 (`kid.pem`) と manifest の署名を照合 |

---

## 🧩 ディレクトリ構成

```plaintext
hotdeploy_full_signed/
├─ HotDeploy.sln
├─ src/
│  ├─ Abstractions/        # IPlugin, IPriceProvider（共通IF）
│  ├─ Host/                # Verifier(ECDSA+SHA256), Loader(ALC), SwapHub
│  ├─ Plugins/
│  │   ├─ Sample.US/       # USDプラグイン
│  │   └─ Sample.CN/       # CNYプラグイン
│  └─ Tooling/             # 鍵生成・署名ツール (keygen / sign)
├─ manifests/              # sample.us.json / sample.cn.json（署名付）
├─ truststore/             # 公開鍵 (kid.pem)
├─ keys/demo/              # 秘密鍵（ローカル署名用）
├─ docs/                   # ARCHITECTURE / SECURITY
└─ .github/workflows/ci.yml
```

---

## 🛠️ セットアップ手順

### 1. ソリューション作成（初回のみ）

```powershell
dotnet new sln -n HotDeploy
dotnet sln HotDeploy.sln add src/Abstractions/Abstractions.csproj --solution-folder Abstractions
dotnet sln HotDeploy.sln add src/Host/Host.csproj                  --solution-folder Host
dotnet sln HotDeploy.sln add src/Plugins/Sample.US/Sample.US.csproj --solution-folder "Plugins\\Sample.US"
dotnet sln HotDeploy.sln add src/Plugins/Sample.CN/Sample.CN.csproj --solution-folder "Plugins\\Sample.CN"
dotnet sln HotDeploy.sln add src/Tooling/Tooling.csproj            --solution-folder Tooling
dotnet sln HotDeploy.sln add README.md docs/ARCHITECTURE.md docs/SECURITY.md LICENSE --solution-folder "Solution Items"
```

### 2. 鍵生成（ECDSA-P256 / PKCS#8形式）

```powershell
$kid = "demo-ecdsa-p256-1"
dotnet run --project src/Tooling/Tooling.csproj -- keygen $kid keys/demo/private.pem truststore/$kid.pem
```

> `truststore/<kid>.pem` のファイル名と manifest 内の `"kid"` は必ず一致させてください。

### 3. ビルド

```powershell
dotnet build HotDeploy.sln -c Release
```

### 4. DLL署名

```powershell
dotnet run --project src/Tooling/Tooling.csproj -- sign `
  src/Plugins/Sample.US/bin/Release/net8.0/Sample.US.dll `
  manifests/sample.us.json `
  demo-ecdsa-p256-1 `
  keys/demo/private.pem

dotnet run --project src/Tooling/Tooling.csproj -- sign `
  src/Plugins/Sample.CN/bin/Release/net8.0/Sample.CN.dll `
  manifests/sample.cn.json `
  demo-ecdsa-p256-1 `
  keys/demo/private.pem
```

### 5. 起動 & ホットスワップ

```powershell
dotnet run --project src/Host/Host.csproj -- manifests/sample.us.json
```

コンソールコマンド例：

```plaintext
quote FIB-001
swap manifests/sample.cn.json
quote FIB-001
swap manifests/sample.us.json
exit
```

---

## 🧪 動作確認ログ例

```plaintext
[Verifier] OK id=Vendor.FIB.US iface=IPriceProvider:v1 version=1.0.0
[Swap] Active provider: Sample.US.PriceProviderUS (US)
[Host] Ready. Commands: 'quote <sku>' | 'swap <manifest.json>' | 'exit'

quote FIB-001
[Quote] FIB-001 -> 1174.00 (Sample.US.PriceProviderUS)

swap manifests/sample.cn.json
[Verifier] OK id=Vendor.FIB.CN iface=IPriceProvider:v1 version=1.0.0
[Swap] Active provider: Sample.CN.PriceProviderCN (CN)

quote FIB-001
[Quote] FIB-001 -> 9470.40 (Sample.CN.PriceProviderCN)
```

---

## 🔒 セキュリティ仕様

| 検証項目 | 内容 |
|-----------|------|
| **署名方式** | ECDSA-P256 + SHA-256 (detached base64 DER) |
| **鍵形式** | PKCS#8 PRIVATE KEY / SubjectPublicKeyInfo PUBLIC KEY |
| **改ざん検知** | DLLハッシュ（sha256）照合、署名不一致でロード拒否 |
| **信頼元制御** | `truststore/<kid>.pem` 単位で鍵ローテ・失効可 |
| **自己診断** | 新モジュール起動後 `SelfTest()` が false の場合 Swap中止 |

---

## 🧭 改善ロードマップ

- [ ] 監査ログ (`swap_success` / `swap_fail_reason`) のJSON出力
- [ ] 公開鍵の有効期限・失効リスト (`revoked.json`)
- [ ] Ed25519対応
- [ ] Canary Swap（部分トラフィック切替）
- [ ] UIフロント（Electron / Avaloniaベース）

---

## 📄 LICENSE

[Apache License 2.0](./LICENSE)  
(See `LICENSE` file for full text)

---

## 💬 備考

- このMVPは `.NET 8` で動作確認済み。
- CLI と Visual Studio の両方から同一構成で再現可能。
- ARM (Jetson / M1) 環境でも ALContext + Verify 機構は動作確認済み。
