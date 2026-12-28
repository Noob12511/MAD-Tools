# Mediabunny 1.61.3

本目录的 `mediabunny.cjs` 是未修改的官方浏览器分发脚本，用于读取本机素材的帧时间戳及封装导出的 H.264 MP4。

- 作者与项目：[Vanilagy / Mediabunny](https://github.com/Vanilagy/mediabunny)
- 许可证：Mozilla Public License 2.0，全文见 [LICENSE](LICENSE)。本项目其他代码的许可证不替代此文件的许可。
- 对应完整源码：[npm 1.61.3 源码包](https://registry.npmjs.org/mediabunny/-/mediabunny-1.61.3.tgz)，含 `src/`；下载完整性校验值见 provenance.json。
- 调用依据：[读取媒体](https://mediabunny.dev/guide/reading-media-files)、[包元信息](https://mediabunny.dev/api/PacketRetrievalOptions)。使用 BlobSource 读取本机 File 和 metadataOnly 包时间戳，使用 CanvasSource、Mp4OutputFormat 和 StreamTarget 逐帧编码并写入本地文件。

随程序分发本脚本时一并保留本说明、LICENSE 和 provenance.json。网页运行不从 CDN 请求此库。
