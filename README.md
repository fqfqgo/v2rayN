# v2rayN · fqfqgo fork

基于 [2dust/v2rayN](https://github.com/2dust/v2rayN) 的个人维护版本，支持 Windows、Linux 和 macOS，以及 [Xray](https://github.com/XTLS/Xray-core)、[sing-box](https://github.com/SagerNet/sing-box) 等核心。

[![Release](https://img.shields.io/github/v/release/fqfqgo/v2rayN?logo=github&label=Release)](https://github.com/fqfqgo/v2rayN/releases)
[![Downloads](https://img.shields.io/github/downloads/fqfqgo/v2rayN/latest/total?logo=github&label=Downloads)](https://github.com/fqfqgo/v2rayN/releases)
[![GPG Signed](https://img.shields.io/badge/GPG-signed-4B32C3?logo=gnuprivacyguard)](https://github.com/fqfqgo/v2rayN/releases)

> [!IMPORTANT]
> 当前维护基线固定为 **7.24.8**。这是紧急安全更新基线，请勿从本仓库的旧版构建降级；下载后应同时校验对应的 GPG 签名。

## 下载

仅从当前 fork 的发布页下载：

https://github.com/fqfqgo/v2rayN/releases

每个发布资产都应同时提供同名 `.sig` 文件，发布页还应包含 `v2rayN-public-key.asc`。不要只校验压缩包能否解压，也不要信任第三方镜像重新打包的文件。

Windows 用户若不方便解压 zip，可下载同版本的 `*-Setup.exe`：它会解压到当前用户目录 `%LocalAppData%\Programs\v2rayN`，创建桌面快捷方式，并登记当前用户卸载信息；不写入系统目录。

## GPG 与资产校验

导入发布页中的公钥，并核对指纹：

```text
A4A6 9C43 2C53 2A5F 21D0
B6EE 1416 2A20 9ADA 306B
```

然后校验下载资产，例如：

```shell
gpg --import v2rayN-public-key.asc
gpg --verify v2rayN-windows-64.zip.sig v2rayN-windows-64.zip
```

只有在签名有效且签名公钥指纹与上方一致时才应使用该资产。`.sig` 必须与被校验文件来自同一个发布版本。

## 支持平台

| Platform / 平台 | x64 | x86 | arm64 | riscv64 | loong64 | ppc64le |
| --- | --- | --- | --- | --- | --- | --- |
| Windows | ✅ | ✅ | ✅ | - | - | - |
| Linux | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| macOS | ✅ | - | ✅ | - | - | - |

Linux x64, ARM64, and PPC64LE builds require **glibc 2.39 or later** for the bundled SQLite library.


最低系统要求：[发布文件介绍](https://github.com/2dust/v2rayN/wiki/Release-files-introduction)
