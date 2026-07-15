Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName WindowsBase

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Format-Size {
    param(
        [long]$Bytes
    )

    if ($Bytes -lt 1KB) { return "$Bytes B" }
    if ($Bytes -lt 1MB) { return ("{0:N1} KB" -f ($Bytes / 1KB)) }
    if ($Bytes -lt 1GB) { return ("{0:N1} MB" -f ($Bytes / 1MB)) }
    return ("{0:N2} GB" -f ($Bytes / 1GB))
}

function Test-PathSafe {
    param(
        [string]$Path
    )

    if ([string]::IsNullOrWhiteSpace($Path)) {
        return $false
    }

    try {
        return Test-Path -LiteralPath $Path -ErrorAction Stop
    } catch {
        return $false
    }
}

function Get-DirectoryStats {
    param(
        [string[]]$Paths
    )

    $totalSize = 0L
    $totalFiles = 0

    foreach ($path in @($Paths | Select-Object -Unique)) {
        if (-not (Test-PathSafe -Path $path)) {
            continue
        }

        try {
            $items = Get-ChildItem -LiteralPath $path -Force -Recurse -ErrorAction SilentlyContinue
            foreach ($item in $items) {
                if ($item -is [System.IO.FileInfo]) {
                    $totalSize += $item.Length
                    $totalFiles += 1
                }
            }
        } catch {
            continue
        }
    }

    return [pscustomobject]@{
        SizeBytes = $totalSize
        FileCount = $totalFiles
    }
}

function Get-RecycleBinStats {
    $recyclePath = "C:\`$Recycle.Bin"
    return Get-DirectoryStats -Paths @($recyclePath)
}

function Get-ChromiumCachePaths {
    param(
        [string]$UserDataRoot
    )

    $profileNames = [System.Collections.Generic.List[string]]::new()
    $profileNames.Add("Default")

    if (Test-PathSafe -Path $UserDataRoot) {
        try {
            foreach ($directory in Get-ChildItem -LiteralPath $UserDataRoot -Force -Directory -ErrorAction SilentlyContinue) {
                if ($directory.Name -like "Profile *" -or
                    $directory.Name -eq "Guest Profile" -or
                    $directory.Name -eq "System Profile") {
                    $profileNames.Add($directory.Name)
                }
            }
        } catch {
        }
    }

    $paths = [System.Collections.Generic.List[string]]::new()
    $relativeCaches = @("Cache", "Code Cache", "GPUCache", "GrShaderCache", "DawnCache")
    foreach ($profile in @($profileNames | Select-Object -Unique)) {
        foreach ($cache in $relativeCaches) {
            $paths.Add((Join-Path $UserDataRoot "$profile\$cache"))
        }
    }

    $paths.Add((Join-Path $UserDataRoot "ShaderCache\GPUCache"))
    $paths.Add((Join-Path $UserDataRoot "GrShaderCache\GPUCache"))
    return @($paths | Select-Object -Unique)
}

function Get-FirefoxCachePaths {
    $profilesRoot = "$env:LOCALAPPDATA\Mozilla\Firefox\Profiles"
    $paths = [System.Collections.Generic.List[string]]::new()

    if (Test-PathSafe -Path $profilesRoot) {
        try {
            foreach ($profile in Get-ChildItem -LiteralPath $profilesRoot -Force -Directory -ErrorAction SilentlyContinue) {
                $paths.Add((Join-Path $profile.FullName "cache2"))
                $paths.Add((Join-Path $profile.FullName "startupCache"))
                $paths.Add((Join-Path $profile.FullName "shader-cache"))
            }
        } catch {
        }
    }

    return @($paths | Select-Object -Unique)
}

function Get-PackagedAppTempPaths {
    $packagesRoot = "$env:LOCALAPPDATA\Packages"
    $paths = [System.Collections.Generic.List[string]]::new()

    if (Test-PathSafe -Path $packagesRoot) {
        try {
            foreach ($package in Get-ChildItem -LiteralPath $packagesRoot -Force -Directory -ErrorAction SilentlyContinue) {
                $paths.Add((Join-Path $package.FullName "TempState"))
                $paths.Add((Join-Path $package.FullName "AC\Temp"))
                $paths.Add((Join-Path $package.FullName "AC\INetCache"))
            }
        } catch {
        }
    }

    return @($paths | Select-Object -Unique)
}

function Get-LargeFiles {
    param(
        [string[]]$Paths,
        [int]$Top = 15
    )

    $files = foreach ($path in $Paths) {
        if (-not (Test-PathSafe -Path $path)) {
            continue
        }

        try {
            Get-ChildItem -LiteralPath $path -Force -Recurse -File -ErrorAction SilentlyContinue
        } catch {
            continue
        }
    }

    return @(
        $files |
            Sort-Object -Property Length -Descending |
            Select-Object -First $Top |
            ForEach-Object {
                [pscustomobject]@{
                    Name = $_.Name
                    Size = Format-Size $_.Length
                    FullPath = $_.FullName
                    Bytes = $_.Length
                }
            }
    )
}

function Set-PanelVisibility {
    param(
        [System.Windows.FrameworkElement]$Panel,
        [bool]$IsVisible
    )

    if ($IsVisible) {
        $Panel.Visibility = [System.Windows.Visibility]::Visible
    } else {
        $Panel.Visibility = [System.Windows.Visibility]::Collapsed
    }
}

function Clear-DirectoryContent {
    param(
        [string]$Path
    )

    if (-not (Test-PathSafe -Path $Path)) {
        return
    }

    $children = Get-ChildItem -LiteralPath $Path -Force -ErrorAction SilentlyContinue
    foreach ($child in $children) {
        try {
            Remove-Item -LiteralPath $child.FullName -Force -Recurse -ErrorAction Stop
        } catch {
            continue
        }
    }
}

function Invoke-CategoryCleanup {
    param(
        [pscustomobject]$Category
    )

    if ($Category.Id -eq "recycle") {
        try {
            Clear-RecycleBin -DriveLetter C -Force -ErrorAction Stop | Out-Null
        } catch {
            # Fall back to direct deletion when Clear-RecycleBin is unavailable or blocked.
            foreach ($path in $Category.Paths) {
                Clear-DirectoryContent -Path $path
            }
        }
        return
    }

    foreach ($path in @($Category.Paths | Select-Object -Unique)) {
        Clear-DirectoryContent -Path $path
    }
}

$categories = @(
    [pscustomobject]@{
        Id = "user-temp"
        Name = "用户临时文件"
        Description = "应用运行过程中产生的临时文件和缓存"
        Paths = @("$env:TEMP", "$env:LOCALAPPDATA\Temp")
        DefaultChecked = $true
        Accent = "#14C784"
    },
    [pscustomobject]@{
        Id = "windows-temp"
        Name = "Windows 临时文件"
        Description = "系统级临时目录中的垃圾文件"
        Paths = @("C:\Windows\Temp")
        DefaultChecked = $true
        Accent = "#FF8A34"
    },
    [pscustomobject]@{
        Id = "prefetch"
        Name = "预读取缓存"
        Description = "旧的启动和加载缓存"
        Paths = @("C:\Windows\Prefetch")
        DefaultChecked = $true
        Accent = "#35A4FF"
    },
    [pscustomobject]@{
        Id = "thumbcache"
        Name = "缩略图缓存"
        Description = "资源管理器图片和视频缩略图缓存"
        Paths = @("$env:LOCALAPPDATA\Microsoft\Windows\Explorer")
        DefaultChecked = $true
        Accent = "#8E63FF"
    },
    [pscustomobject]@{
        Id = "chrome"
        Name = "Chrome 缓存"
        Description = "所有 Chrome 用户配置的网页、代码和显卡缓存"
        Paths = @(Get-ChromiumCachePaths -UserDataRoot "$env:LOCALAPPDATA\Google\Chrome\User Data")
        DefaultChecked = $true
        Accent = "#5C6CFF"
    },
    [pscustomobject]@{
        Id = "edge"
        Name = "Edge 缓存"
        Description = "所有 Edge 用户配置的网页、代码和显卡缓存"
        Paths = @(Get-ChromiumCachePaths -UserDataRoot "$env:LOCALAPPDATA\Microsoft\Edge\User Data")
        DefaultChecked = $true
        Accent = "#10B2E8"
    },
    [pscustomobject]@{
        Id = "firefox"
        Name = "Firefox 缓存"
        Description = "所有 Firefox 用户配置的网页和启动缓存"
        Paths = @(Get-FirefoxCachePaths)
        DefaultChecked = $true
        Accent = "#FF7139"
    },
    [pscustomobject]@{
        Id = "inetcache"
        Name = "IE/系统网络缓存"
        Description = "INetCache 和旧版浏览器缓存"
        Paths = @(
            "$env:LOCALAPPDATA\Microsoft\Windows\INetCache",
            "$env:LOCALAPPDATA\Microsoft\Windows\Temporary Internet Files"
        )
        DefaultChecked = $true
        Accent = "#1E88E5"
    },
    [pscustomobject]@{
        Id = "shader-cache"
        Name = "显卡着色器缓存"
        Description = "DirectX、NVIDIA 和 AMD 可自动重建的缓存"
        Paths = @(
            "$env:LOCALAPPDATA\D3DSCache",
            "$env:LOCALAPPDATA\NVIDIA\DXCache",
            "$env:LOCALAPPDATA\NVIDIA\GLCache",
            "$env:LOCALAPPDATA\NVIDIA\ComputeCache",
            "$env:LOCALAPPDATA\AMD\DxCache",
            "$env:LOCALAPPDATA\AMD\GLCache",
            "$env:LOCALAPPDATA\AMD\VkCache",
            "$env:ProgramData\NVIDIA Corporation\NV_Cache"
        )
        DefaultChecked = $true
        Accent = "#A855F7"
    },
    [pscustomobject]@{
        Id = "app-temp"
        Name = "商店应用临时缓存"
        Description = "Windows 商店应用的 TempState 和网络临时缓存"
        Paths = @(Get-PackagedAppTempPaths)
        DefaultChecked = $true
        Accent = "#0EA5E9"
    },
    [pscustomobject]@{
        Id = "error-reports"
        Name = "系统错误报告"
        Description = "Windows 已归档和排队上传的错误报告"
        Paths = @(
            "$env:ProgramData\Microsoft\Windows\WER\ReportArchive",
            "$env:ProgramData\Microsoft\Windows\WER\ReportQueue",
            "$env:ProgramData\Microsoft\Windows\WER\Temp",
            "$env:LOCALAPPDATA\Microsoft\Windows\WER"
        )
        DefaultChecked = $true
        Accent = "#64748B"
    },
    [pscustomobject]@{
        Id = "update-cache"
        Name = "Windows 更新缓存"
        Description = "更新下载和传递优化缓存；清理后可能需要重新下载"
        Paths = @(
            "C:\Windows\SoftwareDistribution\Download",
            "$env:ProgramData\Microsoft\Windows\DeliveryOptimization\Cache",
            "C:\Windows\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"
        )
        DefaultChecked = $false
        Accent = "#F59E0B"
    },
    [pscustomobject]@{
        Id = "crash-dumps"
        Name = "崩溃转储文件"
        Description = "程序和系统崩溃诊断文件；无需排查故障时可清理"
        Paths = @(
            "$env:LOCALAPPDATA\CrashDumps",
            "C:\Windows\Minidump",
            "C:\Windows\LiveKernelReports"
        )
        DefaultChecked = $false
        Accent = "#EF4444"
    },
    [pscustomobject]@{
        Id = "downloads"
        Name = "下载目录"
        Description = "你的下载文件，默认不勾选"
        Paths = @("$env:USERPROFILE\Downloads")
        DefaultChecked = $false
        Accent = "#F25F5C"
    },
    [pscustomobject]@{
        Id = "recycle"
        Name = "回收站"
        Description = "已删除但仍占用空间的文件"
        Paths = @("C:\`$Recycle.Bin")
        DefaultChecked = $true
        Accent = "#00B894"
    }
)

$largeFileRoots = @(
    "$env:USERPROFILE\Desktop",
    "$env:USERPROFILE\Documents",
    "$env:USERPROFILE\Downloads",
    "$env:USERPROFILE\Videos"
)

$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="C盘清理助手"
        Height="860"
        Width="1280"
        WindowStartupLocation="CenterScreen"
        Background="#F6F8FB"
        ResizeMode="CanResize">
    <Grid>
        <Grid.ColumnDefinitions>
            <ColumnDefinition Width="140"/>
            <ColumnDefinition Width="*"/>
        </Grid.ColumnDefinitions>

        <Border Grid.Column="0" Background="#10C777">
            <StackPanel Margin="0,24,0,24">
                <TextBlock Text="C盘清理" Foreground="White" FontSize="24" FontWeight="Bold" HorizontalAlignment="Center" Margin="0,8,0,24"/>
                <Border Margin="18,10" Background="#B9F0D7" CornerRadius="18" Padding="16">
                    <Button x:Name="NavHomeButton" Content="清理扫描" Background="Transparent" BorderThickness="0" Foreground="#0F8C55" FontSize="20" FontWeight="SemiBold"/>
                </Border>
                <Border Margin="18,10" Background="#14B96F" CornerRadius="18" Padding="16">
                    <Button x:Name="NavLargeFilesButton" Content="大文件分析" Background="Transparent" BorderThickness="0" Foreground="White" FontSize="18"/>
                </Border>
                <Border Margin="18,10" Background="#14B96F" CornerRadius="18" Padding="16">
                    <Button x:Name="NavReportButton" Content="扫描报告" Background="Transparent" BorderThickness="0" Foreground="White" FontSize="18"/>
                </Border>
            </StackPanel>
        </Border>

        <Grid Grid.Column="1" Margin="24">
            <Grid.RowDefinitions>
                <RowDefinition Height="Auto"/>
                <RowDefinition Height="*"/>
            </Grid.RowDefinitions>

            <Border Grid.Row="0" Background="White" CornerRadius="24" Padding="28" Margin="0,0,0,18">
                <Grid>
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="*"/>
                        <ColumnDefinition Width="260"/>
                    </Grid.ColumnDefinitions>

                    <StackPanel>
                        <TextBlock x:Name="TotalSpaceText" Text="可释放 0 B，已选 0 B" FontSize="34" Foreground="#334155" FontWeight="SemiBold"/>
                        <TextBlock x:Name="StatusText" Text="点击立即扫描开始分析 C 盘常见垃圾文件" Margin="0,14,0,14" FontSize="15" Foreground="#64748B"/>
                        <TextBlock x:Name="PageTitleText" Text="清理扫描" FontSize="20" Foreground="#0F172A" FontWeight="SemiBold" Margin="0,0,0,10"/>
                        <Border Background="#EEF2F7" CornerRadius="16" Height="30">
                            <Grid>
                                <Border x:Name="SelectionBar" Background="#FF8A34" CornerRadius="16" HorizontalAlignment="Left" Width="0"/>
                            </Grid>
                        </Border>
                    </StackPanel>

                    <StackPanel Grid.Column="1" HorizontalAlignment="Right" VerticalAlignment="Center">
                        <Button x:Name="ScanButton" Content="立即扫描" Width="190" Height="54" Background="#F1F5F9" Foreground="#0F172A" BorderBrush="#CBD5E1" FontSize="18" Margin="0,0,0,12"/>
                        <Button x:Name="CleanButton" Content="一键清理" Width="190" Height="68" Background="#10C777" Foreground="White" BorderThickness="0" FontSize="24" FontWeight="SemiBold"/>
                    </StackPanel>
                </Grid>
            </Border>

            <Grid Grid.Row="1">
                <Grid x:Name="HomePage">
                    <Grid.RowDefinitions>
                        <RowDefinition Height="Auto"/>
                        <RowDefinition Height="*"/>
                        <RowDefinition Height="Auto"/>
                    </Grid.RowDefinitions>
                    <TextBlock Grid.Row="0" Text="常见可清理项目" FontSize="26" Foreground="#334155" FontWeight="SemiBold" Margin="8,0,0,16"/>
                    <ScrollViewer Grid.Row="1" VerticalScrollBarVisibility="Auto">
                        <WrapPanel x:Name="ItemsPanel" Margin="0,0,0,12"/>
                    </ScrollViewer>
                    <Border Grid.Row="2" Background="White" CornerRadius="18" Padding="18">
                        <TextBlock Text="说明：Windows 更新缓存、崩溃转储和下载目录默认不勾选；需要时可查看大小后手动选择。" Foreground="#64748B" FontSize="14"/>
                    </Border>
                </Grid>

                <Grid x:Name="LargeFilesPage" Visibility="Collapsed">
                    <Grid.RowDefinitions>
                        <RowDefinition Height="Auto"/>
                        <RowDefinition Height="Auto"/>
                        <RowDefinition Height="*"/>
                        <RowDefinition Height="Auto"/>
                    </Grid.RowDefinitions>
                    <TextBlock Grid.Row="0" Text="大文件排行" FontSize="26" Foreground="#334155" FontWeight="SemiBold" Margin="8,0,0,16"/>
                    <TextBlock Grid.Row="1" x:Name="LargeFileStatusText" Text="扫描后将显示桌面、文档、下载、视频目录中的大文件" Margin="8,0,0,14" FontSize="14" Foreground="#64748B"/>
                    <Border Grid.Row="2" Background="White" CornerRadius="24" Padding="18">
                        <ListView x:Name="LargeFileList" BorderThickness="0" Background="Transparent">
                            <ListView.View>
                                <GridView>
                                    <GridViewColumn Header="文件名" Width="260" DisplayMemberBinding="{Binding Name}" />
                                    <GridViewColumn Header="大小" Width="100" DisplayMemberBinding="{Binding Size}" />
                                    <GridViewColumn Header="完整路径" Width="700" DisplayMemberBinding="{Binding FullPath}" />
                                </GridView>
                            </ListView.View>
                        </ListView>
                    </Border>
                    <Border Grid.Row="3" Background="White" CornerRadius="18" Padding="18" Margin="0,18,0,0">
                        <TextBlock Text="说明：这里列出桌面、文档、下载、视频目录里的大文件，方便你手动删除、移动到其他盘，或进一步归档。" Foreground="#64748B" FontSize="14"/>
                    </Border>
                </Grid>

                <Grid x:Name="ReportPage" Visibility="Collapsed">
                    <Grid.RowDefinitions>
                        <RowDefinition Height="Auto"/>
                        <RowDefinition Height="Auto"/>
                        <RowDefinition Height="*"/>
                    </Grid.RowDefinitions>
                    <DockPanel Grid.Row="0" Margin="0,0,0,16">
                        <TextBlock Text="扫描报告" FontSize="26" Foreground="#334155" FontWeight="SemiBold" Margin="8,0,0,0"/>
                        <Button x:Name="ExportButton" Content="导出报告" Width="140" Height="42" Background="#FFF7E8" Foreground="#B45309" BorderBrush="#FACC15" FontSize="16" HorizontalAlignment="Right" DockPanel.Dock="Right"/>
                    </DockPanel>
                    <TextBlock Grid.Row="1" x:Name="ReportStatusText" Text="扫描完成后，这里会显示可导出的文本报告预览。" Margin="8,0,0,14" FontSize="14" Foreground="#64748B"/>
                    <Border Grid.Row="2" Background="White" CornerRadius="24" Padding="18">
                        <TextBox x:Name="ReportPreviewTextBox" IsReadOnly="True" TextWrapping="Wrap" AcceptsReturn="True" VerticalScrollBarVisibility="Auto" BorderThickness="0" Background="Transparent" FontFamily="Consolas" FontSize="14"/>
                    </Border>
                </Grid>
            </Grid>
        </Grid>
    </Grid>
</Window>
"@

$reader = [System.Xml.XmlNodeReader]::new([xml]$xaml)
$window = [Windows.Markup.XamlReader]::Load($reader)

$controls = @{
    TotalSpaceText = $window.FindName("TotalSpaceText")
    StatusText     = $window.FindName("StatusText")
    PageTitleText  = $window.FindName("PageTitleText")
    SelectionBar   = $window.FindName("SelectionBar")
    ScanButton     = $window.FindName("ScanButton")
    ExportButton   = $window.FindName("ExportButton")
    CleanButton    = $window.FindName("CleanButton")
    NavHomeButton  = $window.FindName("NavHomeButton")
    NavLargeFilesButton = $window.FindName("NavLargeFilesButton")
    NavReportButton = $window.FindName("NavReportButton")
    HomePage       = $window.FindName("HomePage")
    LargeFilesPage = $window.FindName("LargeFilesPage")
    ReportPage     = $window.FindName("ReportPage")
    ItemsPanel     = $window.FindName("ItemsPanel")
    LargeFileList  = $window.FindName("LargeFileList")
    LargeFileStatusText = $window.FindName("LargeFileStatusText")
    ReportPreviewTextBox = $window.FindName("ReportPreviewTextBox")
    ReportStatusText = $window.FindName("ReportStatusText")
}

$categoryState = @{}
$script:latestLargeFiles = @()

function Update-SelectionSummary {
    $totalAvailable = 0L
    $totalSelected = 0L

    foreach ($state in $categoryState.Values) {
        $size = [long]$state.SizeBytes
        $totalAvailable += $size
        if ($state.CheckBox.IsChecked) {
            $totalSelected += $size
        }
    }

    $controls.TotalSpaceText.Text = "可释放 $(Format-Size $totalAvailable)，已选 $(Format-Size $totalSelected)"

    $ratio = 0.0
    if ($totalAvailable -gt 0) {
        $ratio = $totalSelected / $totalAvailable
    }

    $maxWidth = 540
    $controls.SelectionBar.Width = $maxWidth * $ratio
}

function New-CategoryCard {
    param(
        [pscustomobject]$Category
    )

    $outer = [System.Windows.Controls.Border]::new()
    $outer.Width = 280
    $outer.Margin = "8"
    $outer.Padding = "18"
    $outer.Background = [System.Windows.Media.BrushConverter]::new().ConvertFromString("White")
    $outer.CornerRadius = [System.Windows.CornerRadius]::new(20)

    $stack = [System.Windows.Controls.StackPanel]::new()

    $top = [System.Windows.Controls.DockPanel]::new()

    $badge = [System.Windows.Controls.Border]::new()
    $badge.Width = 18
    $badge.Height = 18
    $badge.CornerRadius = [System.Windows.CornerRadius]::new(9)
    $badge.Background = [System.Windows.Media.BrushConverter]::new().ConvertFromString($Category.Accent)
    $badge.Margin = "0,4,8,0"
    [void]$top.Children.Add($badge)

    $name = [System.Windows.Controls.TextBlock]::new()
    $name.Text = $Category.Name
    $name.FontSize = 20
    $name.FontWeight = "SemiBold"
    $name.Foreground = [System.Windows.Media.BrushConverter]::new().ConvertFromString("#1F2937")
    [void]$top.Children.Add($name)

    [void]$stack.Children.Add($top)

    $desc = [System.Windows.Controls.TextBlock]::new()
    $desc.Text = $Category.Description
    $desc.Margin = "0,10,0,14"
    $desc.TextWrapping = "Wrap"
    $desc.FontSize = 13
    $desc.Foreground = [System.Windows.Media.BrushConverter]::new().ConvertFromString("#64748B")
    [void]$stack.Children.Add($desc)

    $sizeText = [System.Windows.Controls.TextBlock]::new()
    $sizeText.Text = "待扫描"
    $sizeText.FontSize = 26
    $sizeText.Foreground = [System.Windows.Media.BrushConverter]::new().ConvertFromString($Category.Accent)
    $sizeText.FontWeight = "Bold"
    [void]$stack.Children.Add($sizeText)

    $fileText = [System.Windows.Controls.TextBlock]::new()
    $fileText.Text = "0 个文件"
    $fileText.Margin = "0,4,0,16"
    $fileText.FontSize = 12
    $fileText.Foreground = [System.Windows.Media.BrushConverter]::new().ConvertFromString("#94A3B8")
    [void]$stack.Children.Add($fileText)

    $checkBox = [System.Windows.Controls.CheckBox]::new()
    $checkBox.Content = "加入本次清理"
    $checkBox.IsChecked = $Category.DefaultChecked
    $checkBox.FontSize = 14
    $checkBox.Foreground = [System.Windows.Media.BrushConverter]::new().ConvertFromString("#334155")
    $checkBox.Add_Checked({ Update-SelectionSummary })
    $checkBox.Add_Unchecked({ Update-SelectionSummary })
    [void]$stack.Children.Add($checkBox)

    $outer.Child = $stack

    $categoryState[$Category.Id] = [pscustomobject]@{
        Category = $Category
        SizeBytes = 0L
        FileCount = 0
        SizeText = $sizeText
        FileText = $fileText
        CheckBox = $checkBox
    }

    return $outer
}

function Refresh-CategoryView {
    param(
        [string]$CategoryId,
        [long]$SizeBytes,
        [int]$FileCount
    )

    $state = $categoryState[$CategoryId]
    $state.SizeBytes = $SizeBytes
    $state.FileCount = $FileCount
    $state.SizeText.Text = Format-Size $SizeBytes
    $state.FileText.Text = "$FileCount 个文件"
}

function Refresh-LargeFileView {
    $controls.LargeFileList.Items.Clear()

    foreach ($file in $script:latestLargeFiles) {
        [void]$controls.LargeFileList.Items.Add($file)
    }

    if ($script:latestLargeFiles.Count -eq 0) {
        $controls.LargeFileStatusText.Text = "未发现可展示的大文件，或者相关目录无法访问。"
    } else {
        $controls.LargeFileStatusText.Text = "已列出用户目录中最大的 $($script:latestLargeFiles.Count) 个文件，可据此手动删除或转移。"
    }
}

function Get-ReportLines {
    $lines = [System.Collections.Generic.List[string]]::new()
    $lines.Add("C盘清理扫描报告")
    $lines.Add(("生成时间：{0}" -f (Get-Date -Format "yyyy-MM-dd HH:mm:ss")))
    $lines.Add("")
    $lines.Add("清理项目：")

    foreach ($state in $categoryState.Values | Sort-Object { $_.Category.Name }) {
        $checked = if ($state.CheckBox.IsChecked) { "是" } else { "否" }
        $lines.Add(("- {0} | 大小: {1} | 文件数: {2} | 已勾选: {3}" -f
                $state.Category.Name,
                (Format-Size $state.SizeBytes),
                $state.FileCount,
                $checked))
    }

    $lines.Add("")
    $lines.Add("大文件排行：")
    foreach ($file in $script:latestLargeFiles) {
        $lines.Add(("- {0} | {1} | {2}" -f $file.Size, $file.Name, $file.FullPath))
    }

    return $lines
}

function Refresh-ReportView {
    $lines = Get-ReportLines
    $controls.ReportPreviewTextBox.Text = ($lines -join [Environment]::NewLine)
    $controls.ReportStatusText.Text = "当前页面展示的是可导出的扫描报告预览。"
}

function Show-Page {
    param(
        [string]$PageName
    )

    Set-PanelVisibility -Panel $controls.HomePage -IsVisible ($PageName -eq "home")
    Set-PanelVisibility -Panel $controls.LargeFilesPage -IsVisible ($PageName -eq "large")
    Set-PanelVisibility -Panel $controls.ReportPage -IsVisible ($PageName -eq "report")

    switch ($PageName) {
        "home" {
            $controls.PageTitleText.Text = "清理扫描"
        }
        "large" {
            $controls.PageTitleText.Text = "大文件分析"
        }
        "report" {
            $controls.PageTitleText.Text = "扫描报告"
        }
    }
}

function Export-ScanReport {
    $reportName = "CDrive-Cleanup-Report-{0}.txt" -f (Get-Date -Format "yyyyMMdd-HHmmss")
    $candidateDirs = @(
        (Join-Path $env:USERPROFILE "Desktop"),
        (Join-Path $env:USERPROFILE "Documents"),
        $PSScriptRoot,
        $env:TEMP
    )

    $lines = Get-ReportLines

    $reportPath = $null
    foreach ($dir in $candidateDirs) {
        if (-not $dir) {
            continue
        }

        try {
            if (-not (Test-Path -LiteralPath $dir)) {
                continue
            }

            $candidate = Join-Path $dir $reportName
            [System.IO.File]::WriteAllLines(
                $candidate,
                $lines,
                [System.Text.UTF8Encoding]::new($true)
            )
            $reportPath = $candidate
            break
        } catch {
            continue
        }
    }

    if (-not $reportPath) {
        [System.Windows.MessageBox]::Show("报告导出失败，当前没有可写入的位置。", "导出失败") | Out-Null
        return
    }

    [System.Windows.MessageBox]::Show("报告已导出到：`n$reportPath", "导出完成") | Out-Null
}

function Invoke-Scan {
    $controls.StatusText.Text = "正在扫描常见垃圾文件位置，请稍等..."
    $controls.LargeFileStatusText.Text = "正在分析大文件，这一步会比普通缓存扫描稍慢..."
    $controls.ScanButton.IsEnabled = $false
    $controls.ExportButton.IsEnabled = $false
    $controls.CleanButton.IsEnabled = $false

    foreach ($category in $categories) {
        if ($category.Id -eq "recycle") {
            $stats = Get-RecycleBinStats
        } else {
            $stats = Get-DirectoryStats -Paths $category.Paths
        }

        Refresh-CategoryView -CategoryId $category.Id -SizeBytes $stats.SizeBytes -FileCount $stats.FileCount
    }

    $script:latestLargeFiles = Get-LargeFiles -Paths $largeFileRoots -Top 15
    Refresh-LargeFileView
    Refresh-ReportView

    Update-SelectionSummary
    $controls.StatusText.Text = "扫描完成。勾选你要清理的项目后，点击一键清理。"
    $controls.ScanButton.IsEnabled = $true
    $controls.ExportButton.IsEnabled = $true
    $controls.CleanButton.IsEnabled = $true
}

function Invoke-Cleanup {
    $selected = @($categoryState.Values | Where-Object { $_.CheckBox.IsChecked -and $_.SizeBytes -gt 0 })
    if ($selected.Count -eq 0) {
        [System.Windows.MessageBox]::Show("当前没有可清理且已勾选的项目。", "提示") | Out-Null
        return
    }

    $summary = ($selected | ForEach-Object { $_.Category.Name }) -join "、"
    $selectedBytes = ($selected | Measure-Object -Property SizeBytes -Sum).Sum
    $confirm = [System.Windows.MessageBox]::Show(
        "将清理以下项目：`n$summary`n`n预计释放空间：$(Format-Size $selectedBytes)`n`n是否继续？",
        "确认清理",
        [System.Windows.MessageBoxButton]::OKCancel,
        [System.Windows.MessageBoxImage]::Warning
    )

    if ($confirm -ne [System.Windows.MessageBoxResult]::OK) {
        return
    }

    $controls.StatusText.Text = "正在清理已选项目..."
    $controls.ScanButton.IsEnabled = $false
    $controls.ExportButton.IsEnabled = $false
    $controls.CleanButton.IsEnabled = $false

    foreach ($state in $selected) {
        Invoke-CategoryCleanup -Category $state.Category
    }

    Invoke-Scan
    [System.Windows.MessageBox]::Show("清理完成。建议关闭浏览器等占用缓存的程序后再扫描一次，以获得更完整的结果。", "完成") | Out-Null
}

foreach ($category in $categories) {
    [void]$controls.ItemsPanel.Children.Add((New-CategoryCard -Category $category))
}

Update-SelectionSummary
Refresh-ReportView
Show-Page -PageName "home"

$controls.ScanButton.Add_Click({ Invoke-Scan })
$controls.ExportButton.Add_Click({ Export-ScanReport })
$controls.CleanButton.Add_Click({ Invoke-Cleanup })
$controls.NavHomeButton.Add_Click({ Show-Page -PageName "home" })
$controls.NavLargeFilesButton.Add_Click({ Show-Page -PageName "large" })
$controls.NavReportButton.Add_Click({ Show-Page -PageName "report" })

$window.Add_ContentRendered({
    Invoke-Scan
})

[void]$window.ShowDialog()
