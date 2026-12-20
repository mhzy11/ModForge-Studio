# ModForgeStudio

Windows 上的 Minecraft Java 版物品编辑器。用同一份项目编辑武器和材料，预览模型，分别生成 Fabric 或 NeoForge 模组。

![ModForgeStudio 主界面](docs/editor.png)

## 试做第一把剑

1. 启动程序，在示例项目中选中「烈焰之剑」。拖动模型旋转，滚轮缩放，点击「贴图」查看原图。
2. 修改攻击伤害、耐久或燃烧秒数。燃烧设为 0 即可关闭。可选内置配色或导入 16、32、64 像素的正方形 PNG。
3. 在右上角选择目标加载器。当前支持 Minecraft 1.21.1，Fabric Loader 0.16.14 或 NeoForge 21.1.172。
4. 按 Ctrl+S 保存为 `.mfs`。贴图直接存入项目，移动项目文件后仍可用。
5. 按 Ctrl+B 构建。完成后点击「输出目录」，将对应的 JAR 放进同版本、同加载器实例的 `mods` 目录，再用自己的启动器启动游戏。切换加载器后需重新构建。
6. 在允许命令的测试世界中粘贴属性面板复制的指令，例如 `/give @s ember_forge:ember_blade`。首版物品通过指令获取，暂未加入创造模式物品栏和合成表。

## 构建与导出

- 编辑、预览、存档及导出工程可离线使用。编辑器不管理账号、启动器或游戏实例。
- 「构建 JAR」在项目旁的 `ModForgeBuilds` 里生成独立工程快照，产物位于快照的 `build/libs`。每次生成新目录，旧快照可自行归档。手动改动不会回写到项目。
- 首次构建需要网络。优先使用 `JAVA_HOME` 中的 JDK 21，缺少时下载 Microsoft OpenJDK 21 x64。编辑器在 `%LOCALAPPDATA%\ModForgeStudio\tools` 中管理工具和缓存，校验工具包 SHA-256，无需更改系统环境。Gradle 会下载加载器和 Minecraft 构建依赖。下载中断时可从控制台查看失败地址，再次构建会复用已缓存的依赖。
- 「导出工程」可单独导出可读的 Java、Gradle 配置、注册代码和资源文件。使用 JDK 21 与 Gradle 8.12.1，在导出目录执行 `gradle build`。工程不附带 Gradle Wrapper。

## 从源码启动

使用 Windows x64 和 .NET 10 SDK，桌面端基于 WPF。执行以下 PowerShell 命令。

```powershell
dotnet run --project ModForgeStudio.csproj
```

发布到独立目录。目标机器需安装 .NET 10 Desktop Runtime，复制时保留同目录文件。

```powershell
dotnet publish -c Release -o artifacts/ModForgeStudio
```

## 验证

```powershell
dotnet run -c Release -- --verify ./artifacts/check
Get-Content ./artifacts/check/result.txt
```

离线自检覆盖项目读写、ID 校验、两种加载器的工程生成、贴图和模型生成，以及编辑器选中、编辑和数值检查。结果目录含渲染截图与示例工程。自检不下载游戏或执行 Gradle。
