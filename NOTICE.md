# 第三方组件与素材说明

瓦音盒（ValoMusicBox）的原创代码、工具和图标使用 [MIT 许可证](LICENSE)。构建脚本会把本说明与许可证复制到程序目录。

- **NAudio 1.10.0** 由 Mark Heath 和贡献者开发，© Mark Heath 2020。构建时从 [NuGet](https://www.nuget.org/packages/NAudio/1.10.0) 获取，包与 DLL 均校验 SHA-256。随附 [该版本的 Microsoft Public License](https://github.com/naudio/NAudio/blob/v1.10.0/license.txt)，仓库中的副本位于 `licenses/NAudio-LICENSE.txt`，构建时复制到程序旁。
- **NumPy** 仅用于在构建机合成音效。可选的语音使用本机安装的 Windows 语音包。仓库没有语音库和合成录音。使用 `-ToneOnly` 可以只生成提示音。
- **网易云音乐** 的歌名、艺人、曲目标识与副歌时间用作播放索引。在线倒数指向[清风幻愿上传的节目](https://music.163.com/program?id=2537131572)。项目不提供歌曲文件、该节目的录音或播放凭据。第三方音乐和节目不在本项目的 MIT 授权范围内，请仅使用有权播放和分享的音频。
- **VB-CABLE** 是可选的外部驱动，由 [VB-Audio](https://vb-audio.com/Cable/) 提供。构建和运行程序都不会安装驱动。
- VALORANT / 无畏契约为游戏名称，项目由社区独立开发，与 Riot Games、腾讯、网易及 VB-Audio 无隶属或背书关系。仓库不包含游戏文件。
