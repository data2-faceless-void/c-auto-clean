using System.IO;
using System.Diagnostics;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using AutoClean.Desktop.Models;

namespace AutoClean.Desktop.Services;

public sealed class CleanerService
{
    private static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string RoamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    private static readonly string ProgramData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

    public IReadOnlyList<CleanupCategory> Categories { get; } =
    [
        new CleanupCategory
        {
            Id = "user-temp",
            Name = "用户临时文件",
            Description = "应用运行过程中产生的临时文件和缓存",
            Accent = "#14C784",
            Paths =
            [
                Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar),
                Path.Combine(LocalAppData, "Temp")
            ],
            DefaultChecked = true
        },
        new CleanupCategory
        {
            Id = "windows-temp",
            Name = "Windows 临时文件",
            Description = "系统级临时目录中的垃圾文件",
            Accent = "#FF8A34",
            Paths = [@"C:\Windows\Temp"],
            DefaultChecked = true
        },
        new CleanupCategory
        {
            Id = "prefetch",
            Name = "预读取缓存",
            Description = "旧的启动和加载缓存",
            Accent = "#35A4FF",
            Paths = [@"C:\Windows\Prefetch"],
            DefaultChecked = true
        },
        new CleanupCategory
        {
            Id = "thumbcache",
            Name = "缩略图缓存",
            Description = "资源管理器图片和视频缩略图缓存",
            Accent = "#8E63FF",
            Paths = [Path.Combine(LocalAppData, @"Microsoft\Windows\Explorer")],
            DefaultChecked = true
        },
        new CleanupCategory
        {
            Id = "chrome",
            Name = "Chrome 缓存",
            Description = "所有 Chrome 用户配置的网页、代码和显卡缓存",
            Accent = "#5C6CFF",
            Paths = GetChromiumCachePaths(Path.Combine(LocalAppData, @"Google\Chrome\User Data")),
            DefaultChecked = true
        },
        new CleanupCategory
        {
            Id = "edge",
            Name = "Edge 缓存",
            Description = "所有 Edge 用户配置的网页、代码和显卡缓存",
            Accent = "#10B2E8",
            Paths = GetChromiumCachePaths(Path.Combine(LocalAppData, @"Microsoft\Edge\User Data")),
            DefaultChecked = true
        },
        new CleanupCategory
        {
            Id = "firefox",
            Name = "Firefox 缓存",
            Description = "所有 Firefox 用户配置的网页和启动缓存",
            Accent = "#FF7139",
            Paths = GetFirefoxCachePaths(),
            DefaultChecked = true
        },
        new CleanupCategory
        {
            Id = "inetcache",
            Name = "IE/系统网络缓存",
            Description = "INetCache 和旧版浏览器缓存",
            Accent = "#1E88E5",
            Paths =
            [
                Path.Combine(LocalAppData, @"Microsoft\Windows\INetCache"),
                Path.Combine(LocalAppData, @"Microsoft\Windows\Temporary Internet Files")
            ],
            DefaultChecked = true
        },
        new CleanupCategory
        {
            Id = "shader-cache",
            Name = "显卡着色器缓存",
            Description = "DirectX、NVIDIA 和 AMD 可自动重建的缓存",
            Accent = "#A855F7",
            Paths =
            [
                Path.Combine(LocalAppData, "D3DSCache"),
                Path.Combine(LocalAppData, @"NVIDIA\DXCache"),
                Path.Combine(LocalAppData, @"NVIDIA\GLCache"),
                Path.Combine(LocalAppData, @"NVIDIA\ComputeCache"),
                Path.Combine(LocalAppData, @"AMD\DxCache"),
                Path.Combine(LocalAppData, @"AMD\GLCache"),
                Path.Combine(LocalAppData, @"AMD\VkCache"),
                Path.Combine(ProgramData, @"NVIDIA Corporation\NV_Cache")
            ],
            DefaultChecked = true
        },
        new CleanupCategory
        {
            Id = "app-temp",
            Name = "商店应用临时缓存",
            Description = "Windows 商店应用的 TempState 和网络临时缓存",
            Accent = "#0EA5E9",
            Paths = GetPackagedAppTempPaths(),
            DefaultChecked = true
        },
        new CleanupCategory
        {
            Id = "office-cache",
            Name = "Office 临时缓存",
            Description = "Office 加载项、网络服务缓存和遥测日志（仅处理 1 天前文件）",
            Accent = "#2563EB",
            Paths =
            [
                Path.Combine(LocalAppData, @"Microsoft\Office\16.0\Wef"),
                Path.Combine(LocalAppData, @"Microsoft\Office\16.0\WebServiceCache"),
                Path.Combine(LocalAppData, @"Microsoft\Office\OTele")
            ],
            MinimumFileAgeDays = 1,
            BlockingProcesses = ["WINWORD", "EXCEL", "POWERPNT", "OUTLOOK", "ONENOTE", "MSACCESS", "VISIO"],
            DefaultChecked = true
        },
        new CleanupCategory
        {
            Id = "wps-temp",
            Name = "WPS 临时缓存",
            Description = "WPS Office 临时目录中 1 天前的可再生成文件",
            Accent = "#E5484D",
            Paths = [Path.Combine(RoamingAppData, @"kingsoft\office6\temp")],
            MinimumFileAgeDays = 1,
            BlockingProcesses = ["wps", "et", "wpp", "wpspdf"],
            DefaultChecked = true
        },
        new CleanupCategory
        {
            Id = "onedrive-logs",
            Name = "OneDrive 旧日志",
            Description = "OneDrive 7 天前的日志和诊断记录，不影响同步文件",
            Accent = "#0078D4",
            Paths = [Path.Combine(LocalAppData, @"Microsoft\OneDrive\logs")],
            IncludePatterns = ["*.log", "*.etl", "*.txt", "*.old", "*.bak"],
            MinimumFileAgeDays = 7,
            DefaultChecked = true
        },
        new CleanupCategory
        {
            Id = "error-reports",
            Name = "系统错误报告",
            Description = "Windows 已归档和排队上传的错误报告",
            Accent = "#64748B",
            Paths =
            [
                Path.Combine(ProgramData, @"Microsoft\Windows\WER\ReportArchive"),
                Path.Combine(ProgramData, @"Microsoft\Windows\WER\ReportQueue"),
                Path.Combine(ProgramData, @"Microsoft\Windows\WER\Temp"),
                Path.Combine(LocalAppData, @"Microsoft\Windows\WER")
            ],
            DefaultChecked = true
        },
        new CleanupCategory
        {
            Id = "update-cache",
            Name = "Windows 更新缓存",
            Description = "更新下载和传递优化缓存；清理后可能需要重新下载",
            Accent = "#F59E0B",
            Paths =
            [
                @"C:\Windows\SoftwareDistribution\Download",
                Path.Combine(ProgramData, @"Microsoft\Windows\DeliveryOptimization\Cache"),
                @"C:\Windows\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"
            ],
            DefaultChecked = false
        },
        new CleanupCategory
        {
            Id = "crash-dumps",
            Name = "崩溃转储文件",
            Description = "程序和系统崩溃诊断文件；无需排查故障时可清理",
            Accent = "#EF4444",
            Paths =
            [
                Path.Combine(LocalAppData, "CrashDumps"),
                @"C:\Windows\Minidump",
                @"C:\Windows\LiveKernelReports"
            ],
            DefaultChecked = false
        },
        new CleanupCategory
        {
            Id = "downloads",
            Name = "下载目录",
            Description = "你的下载文件，默认不勾选",
            Accent = "#F25F5C",
            Paths = [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")],
            DefaultChecked = false
        },
        new CleanupCategory
        {
            Id = "recycle",
            Name = "回收站",
            Description = "已删除但仍占用空间的文件",
            Accent = "#00B894",
            Paths = [@"C:\$Recycle.Bin"],
            DefaultChecked = true
        }
    ];

    public IReadOnlyList<string> LargeFileRoots { get; } =
    [
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)
    ];

    public async Task<IReadOnlyList<CategoryScanResult>> ScanCategoriesAsync(CancellationToken cancellationToken)
    {
        return await Task.Run(() =>
        {
            var results = new List<CategoryScanResult>();
            foreach (var category in Categories)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var stats = GetDirectoryStatsWithFiles(category.Paths, category);

                results.Add(new CategoryScanResult
                {
                    Category = category,
                    SizeBytes = stats.SizeBytes,
                    FileCount = stats.FileCount,
                    IsSelected = category.DefaultChecked,
                    FormattedSize = FormatSize(stats.SizeBytes),
                    Files = stats.Files
                });
            }

            return (IReadOnlyList<CategoryScanResult>)results;
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<LargeFileItem>> ScanLargeFilesAsync(int top, CancellationToken cancellationToken)
    {
        return await Task.Run(() =>
        {
            var files = new List<FileInfo>();
            foreach (var path in LargeFileRoots)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!PathExists(path))
                {
                    continue;
                }

                try
                {
                    files.AddRange(new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories));
                }
                catch
                {
                }
            }

            return (IReadOnlyList<LargeFileItem>)files
                .OrderByDescending(file => file.Length)
                .Take(top)
                .Select(file => new LargeFileItem
                {
                    Name = file.Name,
                    Size = FormatSize(file.Length),
                    FullPath = file.FullName,
                    Bytes = file.Length,
                    Extension = file.Extension,
                    CreationTime = file.CreationTime,
                    LastWriteTime = file.LastWriteTime,
                    LastAccessTime = file.LastAccessTime,
                    DirectoryPath = file.DirectoryName ?? "",
                    IsReadOnly = file.IsReadOnly
                })
                .ToList();
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<DirectorySizeItem>> ScanDirectoryAsync(string path, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        return await Task.Run(() =>
        {
            var results = new List<DirectorySizeItem>();

            if (!PathExists(path))
            {
                return (IReadOnlyList<DirectorySizeItem>)results;
            }

            DirectoryInfo[] subDirs;
            try
            {
                subDirs = new DirectoryInfo(path).GetDirectories();
            }
            catch
            {
                return (IReadOnlyList<DirectorySizeItem>)results;
            }

            var (rootFileBytes, rootFileCount) = CalculateImmediateFileUsage(path, cancellationToken);
            if (rootFileCount > 0)
            {
                results.Add(new DirectorySizeItem
                {
                    Name = "当前目录中的文件",
                    FullPath = path,
                    Bytes = rootFileBytes,
                    Size = FormatSize(rootFileBytes),
                    SubDirCount = 0,
                    FileCount = rootFileCount,
                    IsFileAggregate = true
                });
            }

            var total = subDirs.Length;
            for (var i = 0; i < total; i++)
            {
                var dir = subDirs[i];
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report($"[{i + 1}/{total}] 正在分析 {dir.Name} ...");

                long dirSize;
                int fileCount;
                int subDirCount = 0;

                try
                {
                    subDirCount = dir.GetDirectories().Length;
                }
                catch
                {
                }

                (dirSize, fileCount) = CalculateDirectoryUsage(dir.FullName, cancellationToken);

                results.Add(new DirectorySizeItem
                {
                    Name = dir.Name,
                    FullPath = dir.FullName,
                    Bytes = dirSize,
                    Size = FormatSize(dirSize),
                    SubDirCount = subDirCount,
                    FileCount = fileCount
                });
            }

            return (IReadOnlyList<DirectorySizeItem>)results.OrderByDescending(x => x.Bytes).ToList();
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<ApplicationSpaceItem>> ScanApplicationSpaceAsync(
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        return await Task.Run(() =>
        {
            var targets = GetApplicationScanTargets();
            var results = new ConcurrentBag<ApplicationSpaceItem>();
            var completed = 0;
            var drive = new DriveInfo(@"C:\");
            var usedBytes = drive.IsReady ? drive.TotalSize - drive.AvailableFreeSpace : 0;

            Parallel.ForEach(
                targets,
                new ParallelOptions
                {
                    CancellationToken = cancellationToken,
                    MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 2, 4)
                },
                target =>
                {
                    var current = Interlocked.Increment(ref completed);
                    progress?.Report($"[{current}/{targets.Count}] 正在分析 {target.Name} ...");

                    var (bytes, fileCount) = CalculateDirectoryUsage(target.Path, cancellationToken);
                    if (bytes <= 0)
                    {
                        return;
                    }

                    var share = usedBytes > 0 ? (double)bytes / usedBytes * 100 : 0;
                    results.Add(new ApplicationSpaceItem
                    {
                        Name = target.Name,
                        Source = target.Source,
                        FullPath = target.Path,
                        Bytes = bytes,
                        Size = FormatSize(bytes),
                        FileCount = fileCount,
                        DriveShare = $"{share:F1}%"
                    });
                });

            var aggregatedResults = results
                .GroupBy(
                    static item => $"{item.Source}\0{item.Name}",
                    StringComparer.OrdinalIgnoreCase)
                .Select(group =>
                {
                    var bytes = group.Sum(static item => item.Bytes);
                    var representative = group.MaxBy(static item => item.Bytes)!;
                    var share = usedBytes > 0 ? (double)bytes / usedBytes * 100 : 0;
                    return new ApplicationSpaceItem
                    {
                        Name = representative.Name,
                        Source = representative.Source,
                        FullPath = representative.FullPath,
                        Bytes = bytes,
                        Size = FormatSize(bytes),
                        FileCount = group.Sum(static item => item.FileCount),
                        DriveShare = $"{share:F1}%"
                    };
                });

            return (IReadOnlyList<ApplicationSpaceItem>)aggregatedResults
                .OrderByDescending(static item => item.Bytes)
                .Take(100)
                .ToList();
        }, cancellationToken);
    }

    private static List<ApplicationScanTarget> GetApplicationScanTargets()
    {
        var targets = new List<ApplicationScanTarget>();
        var knownPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var localPrograms = Path.Combine(LocalAppData, "Programs");
        var localPackages = Path.Combine(LocalAppData, "Packages");
        var windowsApps = Path.Combine(programFiles, "WindowsApps");

        AddChildApplicationTargets(targets, knownPaths, programFiles, "桌面应用（64 位）", ["WindowsApps"]);
        AddChildApplicationTargets(targets, knownPaths, programFilesX86, "桌面应用（32 位）");
        AddChildApplicationTargets(targets, knownPaths, @"C:\XboxGames", "Xbox 游戏");
        AddChildApplicationTargets(targets, knownPaths, localPrograms, "当前用户安装的应用");
        AddChildApplicationTargets(targets, knownPaths, localPackages, "Microsoft Store 应用数据", normalizePackageName: true);
        AddChildApplicationTargets(targets, knownPaths, LocalAppData, "用户本地应用数据", ["Programs", "Packages"]);
        AddChildApplicationTargets(targets, knownPaths, RoamingAppData, "用户漫游应用数据");
        AddChildApplicationTargets(targets, knownPaths, ProgramData, "所有用户应用数据");

        var storeTargetCount = targets.Count;
        AddChildApplicationTargets(targets, knownPaths, windowsApps, "Microsoft Store 应用", normalizePackageName: true);
        if (targets.Count == storeTargetCount && PathExists(windowsApps))
        {
            AddApplicationTarget(targets, knownPaths, "Microsoft Store 应用", windowsApps, "Microsoft Store 应用");
        }

        return targets;
    }

    private static void AddChildApplicationTargets(
        ICollection<ApplicationScanTarget> targets,
        ISet<string> knownPaths,
        string rootPath,
        string source,
        string[]? excludedNames = null,
        bool normalizePackageName = false)
    {
        if (!PathExists(rootPath))
        {
            return;
        }

        try
        {
            foreach (var directory in new DirectoryInfo(rootPath).EnumerateDirectories())
            {
                if (excludedNames?.Contains(directory.Name, StringComparer.OrdinalIgnoreCase) == true)
                {
                    continue;
                }

                var name = normalizePackageName ? NormalizePackageName(directory.Name) : directory.Name;
                AddApplicationTarget(targets, knownPaths, name, directory.FullName, source);
            }
        }
        catch
        {
        }
    }

    private static void AddApplicationTarget(
        ICollection<ApplicationScanTarget> targets,
        ISet<string> knownPaths,
        string name,
        string path,
        string source)
    {
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
        }
        catch
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(name) || !knownPaths.Add(fullPath))
        {
            return;
        }

        targets.Add(new ApplicationScanTarget(name, fullPath, source));
    }

    private static string NormalizePackageName(string directoryName)
    {
        var separatorIndex = directoryName.IndexOf('_');
        var packageName = separatorIndex > 0 ? directoryName[..separatorIndex] : directoryName;
        return packageName.Replace('.', ' ');
    }

    private static (long Bytes, int FileCount) CalculateDirectoryUsage(string rootPath, CancellationToken cancellationToken)
    {
        long totalBytes = 0;
        var fileCount = 0;
        var pendingDirectories = new Stack<string>();
        pendingDirectories.Push(rootPath);

        while (pendingDirectories.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var currentPath = pendingDirectories.Pop();

            try
            {
                foreach (var filePath in Directory.EnumerateFiles(currentPath))
                {
                    try
                    {
                        var file = new FileInfo(filePath);
                        totalBytes += file.Length;
                        fileCount++;
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }

            try
            {
                foreach (var directoryPath in Directory.EnumerateDirectories(currentPath))
                {
                    try
                    {
                        if ((File.GetAttributes(directoryPath) & FileAttributes.ReparsePoint) == 0)
                        {
                            pendingDirectories.Push(directoryPath);
                        }
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        }

        return (totalBytes, fileCount);
    }

    private static (long Bytes, int FileCount) CalculateImmediateFileUsage(
        string path,
        CancellationToken cancellationToken)
    {
        long totalBytes = 0;
        var fileCount = 0;

        try
        {
            foreach (var filePath in Directory.EnumerateFiles(path))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    totalBytes += new FileInfo(filePath).Length;
                    fileCount++;
                }
                catch
                {
                }
            }
        }
        catch
        {
        }

        return (totalBytes, fileCount);
    }

    private sealed record ApplicationScanTarget(string Name, string Path, string Source);

    public async Task<IReadOnlyList<string>> CleanupAsync(IEnumerable<CategoryScanResult> selected, CancellationToken cancellationToken)
    {
        return await Task.Run<IReadOnlyList<string>>(() =>
        {
            var skippedCategories = new List<string>();

            foreach (var item in selected)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (item.Category.Id == "recycle")
                {
                    TryEmptyRecycleBin();
                    continue;
                }

                if (IsAnyProcessRunning(item.Category.BlockingProcesses))
                {
                    skippedCategories.Add(item.Category.Name);
                    continue;
                }

                foreach (var path in item.Category.Paths.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    ClearDirectoryContent(path, item.Category);
                }
            }

            return skippedCategories;
        }, cancellationToken);
    }

    public string BuildReport(IEnumerable<CategoryScanResult> categories, IEnumerable<LargeFileItem> largeFiles)
    {
        var categoryList = categories.OrderByDescending(static item => item.SizeBytes).ToList();
        var largeFileList = largeFiles.OrderByDescending(static item => item.Bytes).ToList();
        var selectedCategories = categoryList.Where(static item => item.IsSelected).ToList();
        var totalAvailable = categoryList.Sum(static item => item.SizeBytes);
        var selectedBytes = selectedCategories.Sum(static item => item.SizeBytes);
        var cleanupFileCount = categoryList.Sum(static item => item.FileCount);
        var builder = new StringBuilder();
        builder.AppendLine("============================================================");
        builder.AppendLine("                    C 盘清理扫描报告");
        builder.AppendLine("============================================================");
        builder.AppendLine($"生成时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        builder.AppendLine();

        builder.AppendLine("【扫描摘要】");
        builder.AppendLine($"  可清理空间：{FormatSize(totalAvailable)}");
        builder.AppendLine($"  本次已选择：{FormatSize(selectedBytes)}（{selectedCategories.Count} 项）");
        builder.AppendLine($"  垃圾文件数：{cleanupFileCount:N0}");
        builder.AppendLine($"  大文件项目：{largeFileList.Count:N0}");
        builder.AppendLine();

        builder.AppendLine("【清理项目排行】");
        builder.AppendLine("  状态   项目名称                         大小          文件数");
        builder.AppendLine("  ----------------------------------------------------------");

        foreach (var item in categoryList)
        {
            var status = item.IsSelected ? "[已选]" : "[未选]";
            builder.AppendLine($"  {status,-6} {item.Category.Name,-30} {FormatSize(item.SizeBytes),10} {item.FileCount,12:N0}");
        }

        builder.AppendLine();
        builder.AppendLine("【大文件排行】");

        if (largeFileList.Count == 0)
        {
            builder.AppendLine("  未发现可展示的大文件。");
        }
        else
        {
            for (var index = 0; index < largeFileList.Count; index++)
            {
                var file = largeFileList[index];
                builder.AppendLine($"  {index + 1,2}. {file.Size,10}  {file.Name}");
                builder.AppendLine($"      {file.FullPath}");
            }
        }

        builder.AppendLine();
        builder.AppendLine("【处理建议】");
        builder.AppendLine(selectedBytes > 0
            ? $"  • 当前已选择 {FormatSize(selectedBytes)}，确认无误后可执行一键清理。"
            : "  • 当前没有选择清理项目，请在清理扫描页面勾选后再执行。 ");
        builder.AppendLine("  • 大文件建议优先移动到其他磁盘或归档，不建议直接删除未知文件。");
        builder.AppendLine("  • 部分缓存被程序占用时可能无法清理，关闭相关应用后可再次扫描。");
        builder.AppendLine();
        builder.AppendLine("============================================================");

        return builder.ToString();
    }

    public string? ExportReport(string reportContent)
    {
        var reportName = $"CDrive-Cleanup-Report-{DateTime.Now:yyyyMMdd-HHmmss}.txt";
        var candidateDirs = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            AppContext.BaseDirectory,
            Path.GetTempPath()
        };

        foreach (var directory in candidateDirs.Where(static dir => !string.IsNullOrWhiteSpace(dir)))
        {
            try
            {
                if (!Directory.Exists(directory))
                {
                    continue;
                }

                var targetPath = Path.Combine(directory, reportName);
                File.WriteAllText(targetPath, reportContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                return targetPath;
            }
            catch
            {
            }
        }

        return null;
    }

    public bool DeleteLargeFile(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return false;
            }

            File.Delete(path);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool OpenFileLocation(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return false;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{path}\"",
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool OpenDirectory(string path)
    {
        try
        {
            if (!Directory.Exists(path))
            {
                return false;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{path}\"",
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string FormatSize(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        if (bytes < 1024L * 1024)
        {
            return $"{bytes / 1024d:N1} KB";
        }

        if (bytes < 1024L * 1024 * 1024)
        {
            return $"{bytes / 1024d / 1024:N1} MB";
        }

        return $"{bytes / 1024d / 1024 / 1024:N2} GB";
    }

    private static string[] GetChromiumCachePaths(string userDataRoot)
    {
        var profileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Default" };

        try
        {
            foreach (var directory in Directory.EnumerateDirectories(userDataRoot))
            {
                var name = Path.GetFileName(directory);
                if (name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("Guest Profile", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("System Profile", StringComparison.OrdinalIgnoreCase))
                {
                    profileNames.Add(name);
                }
            }
        }
        catch
        {
        }

        var relativeCachePaths = new[] { "Cache", "Code Cache", "GPUCache", "GrShaderCache", "DawnCache" };
        var paths = profileNames
            .SelectMany(profile => relativeCachePaths.Select(cache => Path.Combine(userDataRoot, profile, cache)))
            .ToList();

        paths.Add(Path.Combine(userDataRoot, @"ShaderCache\GPUCache"));
        paths.Add(Path.Combine(userDataRoot, @"GrShaderCache\GPUCache"));
        return paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static string[] GetFirefoxCachePaths()
    {
        var profilesRoot = Path.Combine(LocalAppData, @"Mozilla\Firefox\Profiles");
        var paths = new List<string>();

        try
        {
            foreach (var profile in Directory.EnumerateDirectories(profilesRoot))
            {
                paths.Add(Path.Combine(profile, "cache2"));
                paths.Add(Path.Combine(profile, "startupCache"));
                paths.Add(Path.Combine(profile, "shader-cache"));
            }
        }
        catch
        {
        }

        return paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static string[] GetPackagedAppTempPaths()
    {
        var packagesRoot = Path.Combine(LocalAppData, "Packages");
        var paths = new List<string>();

        try
        {
            foreach (var package in Directory.EnumerateDirectories(packagesRoot))
            {
                paths.Add(Path.Combine(package, "TempState"));
                paths.Add(Path.Combine(package, @"AC\Temp"));
                paths.Add(Path.Combine(package, @"AC\INetCache"));
            }
        }
        catch
        {
        }

        return paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static (long SizeBytes, int FileCount, List<LargeFileItem> Files) GetDirectoryStatsWithFiles(
        IEnumerable<string> paths,
        CleanupCategory category)
    {
        long totalSize = 0;
        var totalFiles = 0;
        var files = new List<LargeFileItem>();

        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!PathExists(path))
            {
                continue;
            }

            try
            {
                foreach (var file in new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    if (!IsEligibleFile(file, category))
                    {
                        continue;
                    }

                    totalSize += file.Length;
                    totalFiles++;
                    files.Add(new LargeFileItem
                    {
                        Name = file.Name,
                        Size = FormatSize(file.Length),
                        FullPath = file.FullName,
                        Bytes = file.Length,
                        Extension = file.Extension,
                        CreationTime = file.CreationTime,
                        LastWriteTime = file.LastWriteTime,
                        LastAccessTime = file.LastAccessTime,
                        DirectoryPath = file.DirectoryName ?? "",
                        IsReadOnly = file.IsReadOnly
                    });
                }
            }
            catch
            {
            }
        }

        return (totalSize, totalFiles, files);
    }

    private static void ClearDirectoryContent(string path, CleanupCategory category)
    {
        if (!PathExists(path))
        {
            return;
        }

        try
        {
            foreach (var filePath in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                try
                {
                    var file = new FileInfo(filePath);
                    if (IsEligibleFile(file, category))
                    {
                        TryDeleteFile(filePath);
                    }
                }
                catch
                {
                }
            }

            foreach (var directory in Directory.EnumerateDirectories(path, "*", SearchOption.AllDirectories)
                         .OrderByDescending(static directory => directory.Length))
            {
                TryDeleteEmptyDirectory(directory);
            }
        }
        catch
        {
        }
    }

    private static bool IsEligibleFile(FileInfo file, CleanupCategory category)
    {
        if (category.MinimumFileAgeDays > 0 &&
            file.LastWriteTimeUtc > DateTime.UtcNow.AddDays(-category.MinimumFileAgeDays))
        {
            return false;
        }

        return category.IncludePatterns.Length == 0 ||
               category.IncludePatterns.Any(pattern =>
                   System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(pattern, file.Name, ignoreCase: true));
    }

    private static bool IsAnyProcessRunning(IEnumerable<string> processNames)
    {
        foreach (var processName in processNames)
        {
            try
            {
                var processes = Process.GetProcessesByName(processName);
                var isRunning = processes.Length > 0;
                foreach (var process in processes)
                {
                    process.Dispose();
                }

                if (isRunning)
                {
                    return true;
                }
            }
            catch
            {
            }
        }

        return false;
    }

    private static bool PathExists(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            return Directory.Exists(path);
        }
        catch
        {
            return false;
        }
    }

    private static void TryDeleteEmptyDirectory(string path)
    {
        try
        {
            Directory.Delete(path, recursive: false);
        }
        catch
        {
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
        }
    }

    [DllImport("Shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath, uint dwFlags);

    private const uint SHERB_NOCONFIRMATION = 0x00000001;
    private const uint SHERB_NOPROGRESSUI = 0x00000002;
    private const uint SHERB_NOSOUND = 0x00000004;

    private static void TryEmptyRecycleBin()
    {
        try
        {
            SHEmptyRecycleBin(IntPtr.Zero, null,
                SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND);
        }
        catch
        {
            ClearDirectoryContent(@"C:\$Recycle.Bin", new CleanupCategory
            {
                Id = "recycle-fallback",
                Name = "回收站",
                Description = "回收站备用清理",
                Accent = "#00B894",
                Paths = [@"C:\$Recycle.Bin"]
            });
        }
    }
}
