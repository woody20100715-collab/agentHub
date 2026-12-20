[简体中文](README.md) · [繁體中文](README.zh-TW.md) · [English](README.en.md) · [日本語](README.ja.md) · [한국어](README.ko.md)

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/agentHub-白色.png">
    <img width="96" src="assets/agentHub-黑色.png" alt="agentHub 标志">
  </picture>
</p>
<h1 align="center">agentHub</h1>
<p align="center">把任务交给一组本机 AI 客户端，集中查看分工、进度和文件变更。</p>
<p align="center"><strong>Windows 10 / 11 · x64 · v1.6.29 · 专有软件</strong></p>
<p align="center"><a href="src/AgentHub/README.md">使用手册</a> · <a href="docs/BUILD.md">构建指南</a> · <a href="docs/ARCHITECTURE.md">架构</a> · <a href="CHANGELOG.md">更新记录</a> · <a href="LICENSE">许可条款</a></p>

**QQ 群** `1132226438` · [加入 Discord](https://discord.gg/vEA2KxFy)

![agentHub 协作视图](docs/images/main.png)

## 开始一次协作

1. 在 Windows 上安装并登录要使用的客户端。打开「客户端管理」，依次检查安装、连通性和可用性。
2. 选择工作文件夹。安排至少一名决策者和一名执行者，按需增加监督者。各角色可根据客户端支持情况选择模型和思考强度。
3. 在输入框描述任务。可以粘贴文件、拖入附件或使用麦克风听写。
4. 从协作图查看当前角色和进度。点击结果中的文件，核对绿色新增和红色删除的内容。
5. 完成审阅后选择接受或拒绝。拒绝时会先确认还原内容。磁盘已有其他修改时会阻止覆盖。

agentHub 通过客户端已有的后台入口调用任务，客户端负责登录、模型连接和计费。应用不会把多个模型直接连在一起。不同客户端对模型切换、目录权限和进度展示的支持不同。

## 文件与后台运行

- **文件工作区** 支持多个标签、目录筛选、代码编辑、图片缩放、PDF 翻页和 Office 文本预览。协作图始终固定在首个标签。
- **修改审阅** 列表中的新增与删除数字对应打开时展示的文件版本。可回看已保存的版本、跳转到下一处更改或还原修改。
- **系统托盘** 点击右上角关闭按钮时，当前窗口隐藏，任务继续运行。单击托盘图标恢复，右键选择「退出」彻底关闭。可在「设置 → 常规」关闭此行为。
- **本地偏好** 支持五种界面语言、深浅色主题、背景照片、通知、快捷键、星轨启动动画和离线语音听写。

<details>
<summary>查看文件审阅、托盘设置和安装界面</summary>

![文件审阅](docs/images/review.png)
![常规设置](docs/images/tray.png)
![安装界面](docs/images/setup.png)

</details>

## 安装与构建

使用授权渠道提供的 Windows x64 安装程序，或将完整运行包解压到本机目录。升级前先从系统托盘退出已运行的版本。额外安装说明见[安装器文档](src/installer/README.md)。

从源码构建需要 Windows x64、.NET Framework 4.8、Python 3.11 及以上版本和 Pillow。首次构建会下载并校验编辑器、语音组件和 SDK 引用。详见[构建指南](docs/BUILD.md)。

```powershell
python -m pip install -r requirements.txt
.\build.ps1
```

## 数据与权限

聊天、设置、背景和更改记录存放在当前用户的本地目录中。任务提示、必要的历史内容和所选附件会交给本机客户端，客户端可能将这些内容发送到其服务。授权客户端写入前请核对工作目录，并备份重要文件。参见[数据处理说明](docs/PRIVACY.md)。

## 权利声明

© 2026 [woody20100715-collab](https://github.com/woody20100715-collab)。保留所有权利。

未经许可，禁止对原创部分二次修改、重新发布、换标分发、删除署名或冒充作者。访问本仓库不代表获得发布授权。适用例外和完整条款见[专有许可](LICENSE)、[版权说明](COPYRIGHT.md)与[第三方声明](THIRD_PARTY_NOTICES.md)。
