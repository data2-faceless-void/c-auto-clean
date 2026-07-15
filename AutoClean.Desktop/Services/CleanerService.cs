using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using AutoClean.Desktop.Models;

namespace AutoClean.Desktop.Services;

public sealed class CleanerService
{
    private static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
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
                var stats = category.Id == "recycle"
                    ? GetDirectoryStatsWithFiles([@"C:\$Recycle.Bin"])
                    : GetDirectoryStatsWithFiles(category.Paths);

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

            var total = subDirs.Length;
            for (var i = 0; i < total; i++)
            {
                var dir = subDirs[i];
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report($"[{i + 1}/{total}] 正在分析 {dir.Name} ...");

                long dirSize = 0;
                int fileCount = 0;
                int subDirCount = 0;

                try
                {
                    subDirCount = dir.GetDirectories().Length;
                }
                catch
                {
                }

                try
                {
                    foreach (var file in dir.EnumerateFiles("*", SearchOption.AllDirectories))
                    {
                        dirSize += file.Length;
                        fileCount++;
                    }
                }
                catch
                {
                }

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

    public async Task CleanupAsync(IEnumerable<CategoryScanResult> selected, CancellationToken cancellationToken)
    {
        await Task.Run(() =>
        {
            foreach (var item in selected)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (item.Category.Id == "recycle")
                {
                    TryEmptyRecycleBin();
                    continue;
                }

                foreach (var path in item.Category.Paths.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    ClearDirectoryContent(path);
                }
            }
        }, cancellationToken);
    }

    public string BuildReport(IEnumerable<CategoryScanResult> categories, IEnumerable<LargeFileItem> largeFiles)
    {
        var builder = new StringBuilder();
        builder.AppendLine("C盘清理扫描报告");
        builder.AppendLine($"生成时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        builder.AppendLine();
        builder.AppendLine("清理项目：");

        foreach (var item in categories.OrderBy(x => x.Category.Name, StringComparer.CurrentCulture))
        {
            builder.AppendLine($"- {item.Category.Name} | 大小: {FormatSize(item.SizeBytes)} | 文件数: {item.FileCount} | 已勾选: {(item.IsSelected ? "是" : "否")}");
        }

        builder.AppendLine();
        builder.AppendLine("大文件排行：");

        foreach (var file in largeFiles)
        {
            builder.AppendLine($"- {file.Size} | {file.Name} | {file.FullPath}");
        }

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

    private static (long SizeBytes, int FileCount, List<LargeFileItem> Files) GetDirectoryStatsWithFiles(IEnumerable<string> paths)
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

    private static void ClearDirectoryContent(string path)
    {
        if (!PathExists(path))
        {
            return;
        }

        try
        {
            foreach (var directory in Directory.EnumerateDirectories(path))
            {
                TryDeleteDirectory(directory);
            }

            foreach (var file in Directory.EnumerateFiles(path))
            {
                TryDeleteFile(file);
            }
        }
        catch
        {
        }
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

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            Directory.Delete(path, recursive: true);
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
            ClearDirectoryContent(@"C:\$Recycle.Bin");
        }
    }
}
