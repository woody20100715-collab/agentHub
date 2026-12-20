# 架构与执行流程

主程序使用 C# 和 WPF。客户端适配、文件工作区、对话记录和设置都在本机应用内。离线语音识别在独立的 x64 进程内运行。

```mermaid
flowchart LR
    U[用户] --> H[agentHub]
    H --> P[决策客户端]
    P -->|任务分配| H
    H --> E[执行客户端]
    E -->|文件与结果| H
    H --> R[可选监督客户端]
    R -->|复核意见| H
    H --> F[文件审阅]
    H --> C[对话与设置]
```

| 目录或模块 | 职责 |
| --- | --- |
| src/AgentHub/Desktop.cs、SystemTray.cs | 单实例窗口、托盘、恢复和退出 |
| src/AgentHub/Dispatch.cs、Sessions.cs | 团队角色、分派、串行写入、汇总与取消 |
| src/AgentHub/ClientCatalog.cs、ClientCommands.cs、ClientRuntime.cs | 客户端发现、命令适配、输出与状态 |
| src/AgentHub/WorkspaceBinding.cs、FileTracking.cs | 工作文件夹标识、写入观察和修改记录 |
| src/AgentHub/FileTabs.cs、FileEditor.cs、FileDiff.cs | 固定协作图、编辑、行级对比与显示 |
| src/AgentHub/Storage.cs、FileHistory.cs | 用户级加密保存、版本和对话恢复 |
| src/AgentHub/SpeechRuntime | 本地语音解码进程 |
| src/prism-launch | 星轨渲染与离线素材生成 |
| src/installer | WPF 安装界面与 Windows Installer 集成 |

## 生命周期

应用通过单实例互斥量识别重复启动。再次启动会唤醒原窗口。默认关窗会保存当前状态并隐藏窗口，既有任务和托盘通知继续工作。显式退出会处理未保存文件、停止后台任务并释放托盘图标。

## 文件处理

执行前核对目录身份，执行中观察变化。记录中的文件名和增删统计关联到实际保存的版本。修改前后的文本用于差异审阅。多个程序同时操作、快速连续保存、大文件或不可访问目录可能造成记录不完整。实际文件和客户端回执是核验结果的重要依据。
