# 磊哥鼠标伙伴

<img src="docs/mascot.png" alt="磊哥像素小人，黑白球衣和黄色熊猫短裤" width="160">

Windows 10/11 桌面光标伙伴。磊哥会一直抱着鼠标指针，移动时跟着摆，左键点击时抱紧弹跳，按住拖动时被光标拽着走，右键点击时抱着光标左右晃动。

![移动、点击和拖动时的互动预览](docs/preview.gif)

## 直接使用

[下载 Windows 互动版 ZIP](https://github.com/tux298/leige/raw/refs/heads/main/dist/classmate-pointer-companion-win.zip)，完整解压后双击「同学鼠标伙伴.exe」。运行后，右键单击任务栏右下角的托盘图标，可暂停、继续、调整小人大小或退出。程序使用当前 Windows 指针，退出后小人会消失。

## 给 AI 助手的安装说明

可把这句话直接发给能在 Windows 本机执行 PowerShell 的 AI 助手：

> 请按 https://github.com/tux298/leige 的 README，把磊哥鼠标伙伴安装到我当前登录的 Windows 用户，立即启动并确认它在桌面会话中运行。

在用户当前登录的 Windows 桌面会话中执行下面的 PowerShell。程序免安装，无需管理员权限或 Python。默认大小为「标准」，启动后可在托盘菜单调整。安装目录为 %LOCALAPPDATA%\Programs\ClassmatePointerCompanion。

~~~powershell
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT' -or -not $env:LOCALAPPDATA) {
    throw '请在用户当前登录的 Windows 电脑上运行。'
}
$session = (Get-Process -Id $PID).SessionId
if (-not (Get-Process explorer -ErrorAction SilentlyContinue |
          Where-Object SessionId -eq $session)) {
    throw '请在当前用户的 Windows 桌面会话中运行。'
}

$source = 'https://raw.githubusercontent.com/tux298/leige/main/dist/classmate-pointer-companion-win.zip'
$expected = '0D2D762615FD57057C14E0D9E3368870E55D6553449189699128270BB737168E'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('leige-' + [guid]::NewGuid().ToString('N'))
$zip = Join-Path $temp 'leige.zip'
$stage = Join-Path $temp 'package'
$install = Join-Path $env:LOCALAPPDATA 'Programs\ClassmatePointerCompanion'
$name = '同学鼠标伙伴.exe'
$exe = Join-Path $install $name
New-Item -ItemType Directory -Path $temp | Out-Null

try {
    Invoke-WebRequest -Uri $source -OutFile $zip -UseBasicParsing
    if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $expected) {
        throw '压缩包 SHA-256 不匹配，请重新获取仓库 README 和下载包。'
    }
    Expand-Archive -LiteralPath $zip -DestinationPath $stage
    $candidate = Join-Path $stage $name
    if (!(Test-Path -LiteralPath $candidate -PathType Leaf)) {
        throw '解压包中没有找到同学鼠标伙伴.exe。'
    }

    Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($name)) -ErrorAction SilentlyContinue |
        Where-Object { $_.SessionId -eq $session -and $_.Path -eq $exe } |
        ForEach-Object {
            Stop-Process -Id $_.Id
            if (!$_.WaitForExit(5000)) { throw '旧版尚未退出。' }
        }
    New-Item -ItemType Directory -Path $install -Force | Out-Null
    Copy-Item -LiteralPath $candidate -Destination $exe -Force
    Copy-Item -LiteralPath (Join-Path $stage '使用说明.txt') -Destination $install -Force
    $process = Start-Process -FilePath $exe -WorkingDirectory $install -WindowStyle Hidden -PassThru
    if ($process.WaitForExit(1500)) {
        throw "程序启动后立即退出，退出码为 $($process.ExitCode)。若桌面已有另一个手动启动的副本，请从托盘退出那个副本后重试。"
    }
    if ($process.SessionId -ne $session) { throw '程序未在当前桌面会话中启动。' }
    "已启动。进程 ID：$($process.Id)。请移动鼠标查看效果。"
} finally {
    foreach ($file in @($zip, (Join-Path $stage $name), (Join-Path $stage '使用说明.txt'))) {
        if (Test-Path -LiteralPath $file -PathType Leaf) { Remove-Item -LiteralPath $file }
    }
    foreach ($directory in @($stage, $temp)) {
        if ((Test-Path -LiteralPath $directory -PathType Container) -and
            !(Get-ChildItem -LiteralPath $directory -Force)) {
            Remove-Item -LiteralPath $directory
        }
    }
}
~~~

安装后让用户移动鼠标、左键点击和按住拖动，确认小人有反应。托盘图标可能在任务栏右下角的「^」菜单里。

退出时右键单击托盘图标并选择「退出」。如果要移除，退出后删除安装目录中的「同学鼠标伙伴.exe」和「使用说明.txt」即可。程序没有开机自启设置。

## 从源码构建

在 Windows PowerShell 中运行下方命令。脚本使用 Windows 自带的 .NET Framework C# 编译器，并把像素小人嵌进可执行文件。

~~~powershell
.\build.ps1
~~~

生成的程序位于 build\classmate-pointer-companion.exe。
