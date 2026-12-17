# QuinCoach 0.10 · 复奏本地实验

支持规程序列 I、单人规程 20、复奏「二重奏」。模型和训练服务在本机运行。无需游戏账号即可测试模型和完整模拟。桌面程序只给建议，玩家自行操作。

## 在 Windows 上开始

1. 完整解压试用包。Windows 主程序为根目录的 HongxueCompanion.exe。先退出旧版及托盘进程，再启动新版本。只用规则建议时无需 WSL。
2. 在「运营」选择「复奏 · 二重奏」。HUD 桥接的 band_bonus 也能选中复奏。购买干员复奏本身不会切换策略。识别到本轮购入合成后，助手勾选「本轮已触发二重奏」，换回合清除。若 HUD 补录、漏记或手工推演导致偏差，可点击校正。
3. 要对照模型或训练，使用 WSL 2 的 Ubuntu 24.04 作为默认发行版。首次安装可在管理员 PowerShell 执行 `wsl --install -d Ubuntu-24.04`，按系统提示重启和创建用户。已有 WSL 时用 `wsl -l -v` 核对默认发行版。在 Ubuntu 中准备依赖。

```bash
sudo apt update
sudo apt install -y git curl ca-certificates python3-venv build-essential
```

4. 完整训练另需 Rust stable 和 Cargo。已安装可跳过。Ubuntu 中可按 [Rust 官方说明](https://www.rust-lang.org/tools/install) 安装。验证过 Rust 1.93.0、Python 3.12、Node 22.20 / 24 和 PyTorch 2.8.0 CPU。若系统没有 Node 22+，setup 会在专用虚拟环境安装 Node 22.20。
5. 回到 Windows，进入解压包的 AlphaArk 目录，在文件夹地址栏输入 powershell 并回车。使用源码时进入 tools/AlphaArk。以下命令都在这个窗口运行。首次安装需联网访问 GitHub、PyPI，训练还会访问 PyTorch、crates.io。默认下载和训练目录位于 WSL 的 `~/.local/share/quin-alpha`。

### 先看基础模型

```powershell
.\coach.cmd setup lite
.\coach.cmd smoke base
.\coach.cmd serve base
```

setup 已包含一次 smoke。样例为三回合、二本、4 金，有普通镜匠两张、精锐角峰一张。应看到第一候选 buy、index 0，指向镜匠。排名分数是 logits，不能当通关概率。保持 serve 窗口打开，在复奏面板勾选「本地模型对照」。手动推演也可输入回合 3、本数 2、资金 4、升级价 7，持有填 `镜匠 镜匠 角峰*`，商店填 `镜匠=2 奥斯塔=3 复奏=3`，选择强制普通商店。手动持有缺少场备位置，结果允许与 sample.json 不同。关闭服务用 Ctrl+C。更换模型后，重新勾选对照以触发新请求。

### 训练及完整模拟

根据本地环境二选一。优先尝试 CPU 小规模验证。在 WSL 可用 NVIDIA CUDA 的情况下，改用 `setup cu128` 安装 CUDA 12.8 版 PyTorch。输出 CUDA True 才表示 PyTorch 可用显卡。对局采样仍以 CPU 运行为主。首次编译需要时间。

```powershell
.\coach.cmd setup cpu
.\coach.cmd test 8
.\coach.cmd train 1 4
.\coach.cmd compare 32
.\coach.cmd serve local
```

| 命令 | 作用 |
|---|---|
| test 8 | 仅评测原模型，8 个固定种子，各测 6 个隐藏核心 |
| train 1 4 | 从上游 .pt 微调到总计第 1 轮，每轮 4 局，适合流程测试 |
| train 2 4 | 同一目录从 state.pt 恢复优化器，续到第 2 轮 |
| train 10 32 | 续到第 10 轮，每轮 32 局。先评估内存与速度 |
| compare 32 | 基础、当前本地权重各跑 32 局，逐种子配对，统计改善、持平和回退的局数 |
| smoke local | 使用最新导出的本地模型执行样例和边界检查 |
| serve local | 用本地模型服务助手。训练后重启服务加载新权重 |

评测采用从 9700000 开始的固定种子，训练采样从 70000000 开始。评测以全部种子数乘 6 为分母，未到隐藏核心计零。6 个分支共享前期，应按种子理解样本量。模拟器可以获得完整状态和站位生成器，实机识别的效果需另测。

训练目录为 `~/.local/share/quin-alpha/runs/local`。log.txt 为训练日志，state.pt 为续训检查点，cur 和 cur.json 用于推理，paired-*/report.json 为每次评测报告，同目录保留 games.json。重新使用相同总轮数不会多训练一轮。需要提前停止时，在 Ubuntu 中执行 `touch ~/.local/share/quin-alpha/runs/local/stop`，当前迭代结束后保存。训练期间避免强行中断写盘。只加载可信的本地检查点。首次微调不覆盖基础权重。

Linux 或 WSL 中直接运行 `bash coach.sh` 并附相同参数。可在 shell 中通过环境变量指定独立实验名、线程数、每批决策数、学习率和内置周期评测局数。新实验的比较和推理要沿用相同 RUN。单独运行 serve 需传绝对交换目录。

```bash
RUN=trial2 JOBS=4 MB=64 LR=0.000003 EVAL=4 bash coach.sh train 2 8
RUN=trial2 bash coach.sh compare 32
bash coach.sh predict base < sample.json
```

predict 每行接收一份 JSON。index 从 0 开始，buy 和 offer 索引 shop，field 和 sell 索引 units。若已从源码构建，启动 `bash coach.sh serve base /tmp/quin-test` 后，在同一 Linux 环境的仓库根目录可执行 `dotnet run --project tools/CoachChecks -- --alpha /tmp/quin-test` 验证 C# 请求、回复与切换三选一。

## 数据范围和限制

- 训练使用 Alpha-Ark 的 Rust 环境、真实战斗模拟、站位生成器和 PPO，用模拟局生成样本。当前版本不会将实机记录直接用作训练数据。
- 对照面板使用上游 JS 候选动作、分词和网络前向。只在勾选且复奏生效时交换当前局面。文件为 `%LOCALAPPDATA%\QuinCoach\alpha\request.json` 和 `reply.json`，覆盖保留最新一份，可在退出后移除。每次请求有独立标识，切换局面丢弃旧回复。推理耗时不包含画面识别和跨系统文件传输。
- 支持按卡价和资金过滤购买、刷新、升本、冻结、上场、受限出售、奖励选择和结束整备。冻结需已知未冻结。卖出仅考虑独立普通整备卡，跳过保护名单，本局面存在未知位置时禁用模型卖出和上场。卡名未匹配或输入缺失时查看规则建议。干员缺价时显示估价提示，装备缺价时等待核价。
- 实机输入覆盖回合、等级、资金、升本、免费刷新、刷新数、干员数量和品质、场备、商店、部分禁用与盟约层数。未知位置按整备区估计，未知生命按初始值，未读层数、交易计数和缺失地形特征以默认值近似。装备携带、完整地形、敌方阵容、真实格子与购买时间尚未同步。模型没有独立的本轮首碰标志，规则建议单独处理该标志。对照结果不自动替换「现在做」。
- 保持每次只运行一个 serve。长时间提示未响应时检查 WSL 默认发行版、服务窗口和交换路径，取消再勾选。低显存可在 Ubuntu 使用 `MB=32 JOBS=2 bash coach.sh train 1 4`。

## 引用和许可

运行时按固定提交下载 [Archettto/alpha-ark](https://github.com/Archettto/alpha-ark/tree/832e8b46e581e0ad26911746934d6c0d6ba3df75) 和 [sganggs/Stronghold-Protocol](https://github.com/sganggs/Stronghold-Protocol/tree/3af8a386d5d6c1a2d7c74d7e288ac575b69b7ffa)，在独立副本应用 Alpha-Ark 发布的数据与代码补丁。使用 [v0.3.0 权重](https://github.com/Archettto/alpha-ark/releases/tag/v0.3.0)，下载校验见 SHA256SUMS。上游代码 GPL-3.0-or-later，权重与报告 CC BY-NC 4.0，游戏数据归原权利人。仅供个人非商业学习。详见 [Alpha-Ark NOTICE](https://github.com/Archettto/alpha-ark/blob/main/NOTICE.md)。安装包不含上述两个项目的源码、模型或训练数据。
