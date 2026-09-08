using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AutoClean.Desktop.Models;

namespace AutoClean.Desktop.Services;

public sealed class AiAnalysisService
{
    private static readonly HttpClient HttpClient = new()
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

    public async Task<string> AnalyzeDirectoryAsync(
        string path,
        string displayName,
        AiSettings settings,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        if (!AiSettingsStore.IsConfigured(settings))
        {
            throw new InvalidOperationException("请先配置 AI 服务（API 地址、密钥和模型）。");
        }

        if (!Directory.Exists(path) && !File.Exists(path))
        {
            throw new DirectoryNotFoundException($"路径不存在：{path}");
        }

        progress?.Report("正在采样目录内容...");
        var inventory = await Task.Run(
            () => BuildDirectoryInventory(path, cancellationToken),
            cancellationToken);

        progress?.Report("正在请求 AI 分析...");
        var prompt = BuildUserPrompt(displayName, path, inventory);
        return await CallChatCompletionsAsync(settings, prompt, cancellationToken);
    }

    public async Task TestConnectionAsync(AiSettings settings, CancellationToken cancellationToken)
    {
        if (!AiSettingsStore.IsConfigured(settings))
        {
            throw new InvalidOperationException("请先配置 AI 服务（API 地址、密钥和模型）。");
        }

        var reply = await CallChatCompletionsAsync(
            settings,
            "请只回复：连接成功",
            cancellationToken);

        if (string.IsNullOrWhiteSpace(reply))
        {
            throw new InvalidOperationException("AI 返回为空。");
        }
    }

    private static string BuildDirectoryInventory(string rootPath, CancellationToken cancellationToken)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"目标路径：{rootPath}");

        if (File.Exists(rootPath))
        {
            try
            {
                var file = new FileInfo(rootPath);
                builder.AppendLine($"类型：文件");
                builder.AppendLine($"大小：{CleanerService.FormatSize(file.Length)}");
                builder.AppendLine($"修改时间：{file.LastWriteTime:yyyy-MM-dd HH:mm:ss}");
            }
            catch (Exception ex)
            {
                builder.AppendLine($"读取文件信息失败：{ex.Message}");
            }

            return builder.ToString();
        }

        builder.AppendLine("类型：目录");
        builder.AppendLine();
        builder.AppendLine("【顶层条目（按大小估算排序，最多 30 项）】");

        var topEntries = new List<(string Name, string Kind, long Bytes, string FullPath)>();

        try
        {
            foreach (var dir in Directory.EnumerateDirectories(rootPath))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var info = new DirectoryInfo(dir);
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }

                    var (bytes, _) = CalculateDirectoryUsageLimited(dir, maxFiles: 8000, cancellationToken);
                    topEntries.Add((info.Name, "目录", bytes, info.FullName));
                }
                catch
                {
                }
            }

            foreach (var filePath in Directory.EnumerateFiles(rootPath))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var file = new FileInfo(filePath);
                    topEntries.Add((file.Name, "文件", file.Length, file.FullName));
                }
                catch
                {
                }
            }
        }
        catch (Exception ex)
        {
            builder.AppendLine($"枚举顶层失败：{ex.Message}");
        }

        foreach (var entry in topEntries.OrderByDescending(static x => x.Bytes).Take(30))
        {
            builder.AppendLine($"- [{entry.Kind}] {entry.Name} | {CleanerService.FormatSize(entry.Bytes)} | {entry.FullPath}");
        }

        builder.AppendLine();
        builder.AppendLine("【目录内较大文件（递归采样，最多 40 个）】");
        var largeFiles = FindLargeFiles(rootPath, maxFiles: 40, maxVisited: 12000, cancellationToken);
        if (largeFiles.Count == 0)
        {
            builder.AppendLine("- （未采样到可访问的文件，可能权限不足）");
        }
        else
        {
            foreach (var file in largeFiles)
            {
                builder.AppendLine(
                    $"- {file.Name} | {CleanerService.FormatSize(file.Bytes)} | 修改 {file.LastWriteTime:yyyy-MM-dd} | {file.FullPath}");
            }
        }

        builder.AppendLine();
        builder.AppendLine("【常见可清理特征目录命中情况】");
        AppendKnownCacheHints(builder, rootPath, cancellationToken);

        return builder.ToString();
    }

    private static void AppendKnownCacheHints(
        StringBuilder builder,
        string rootPath,
        CancellationToken cancellationToken)
    {
        string[] keywords =
        [
            "cache", "caches", "temp", "tmp", "log", "logs", "crash", "crashdumps",
            "dump", "dumps", "prefetch", "thumbnail", "shader", "code cache",
            "gpucache", "packages", "installer", "download", "update", "updates"
        ];

        var hits = new List<(string Path, long Bytes)>();
        var pending = new Stack<string>();
        pending.Push(rootPath);
        var visited = 0;

        while (pending.Count > 0 && visited < 4000 && hits.Count < 25)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = pending.Pop();
            visited++;

            try
            {
                foreach (var dir in Directory.EnumerateDirectories(current))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                        {
                            continue;
                        }

                        var name = Path.GetFileName(dir);
                        if (keywords.Any(k => name.Contains(k, StringComparison.OrdinalIgnoreCase)))
                        {
                            var (bytes, _) = CalculateDirectoryUsageLimited(dir, maxFiles: 2000, cancellationToken);
                            if (bytes > 0)
                            {
                                hits.Add((dir, bytes));
                            }
                        }

                        if (visited < 4000)
                        {
                            pending.Push(dir);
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

        if (hits.Count == 0)
        {
            builder.AppendLine("- 未明显命中常见缓存/日志关键词目录");
            return;
        }

        foreach (var hit in hits.OrderByDescending(static x => x.Bytes).Take(20))
        {
            builder.AppendLine($"- {CleanerService.FormatSize(hit.Bytes)} | {hit.Path}");
        }
    }

    private static List<(string Name, string FullPath, long Bytes, DateTime LastWriteTime)> FindLargeFiles(
        string rootPath,
        int maxFiles,
        int maxVisited,
        CancellationToken cancellationToken)
    {
        var heap = new List<(string Name, string FullPath, long Bytes, DateTime LastWriteTime)>();
        var pending = new Stack<string>();
        pending.Push(rootPath);
        var visited = 0;

        while (pending.Count > 0 && visited < maxVisited)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = pending.Pop();

            try
            {
                foreach (var filePath in Directory.EnumerateFiles(current))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    visited++;
                    try
                    {
                        var info = new FileInfo(filePath);
                        heap.Add((info.Name, info.FullName, info.Length, info.LastWriteTime));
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
                foreach (var dir in Directory.EnumerateDirectories(current))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) == 0)
                        {
                            pending.Push(dir);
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

        return heap
            .OrderByDescending(static x => x.Bytes)
            .Take(maxFiles)
            .ToList();
    }

    private static (long Bytes, int FileCount) CalculateDirectoryUsageLimited(
        string rootPath,
        int maxFiles,
        CancellationToken cancellationToken)
    {
        long totalBytes = 0;
        var fileCount = 0;
        var pending = new Stack<string>();
        pending.Push(rootPath);

        while (pending.Count > 0 && fileCount < maxFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = pending.Pop();

            try
            {
                foreach (var filePath in Directory.EnumerateFiles(current))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        totalBytes += new FileInfo(filePath).Length;
                        fileCount++;
                        if (fileCount >= maxFiles)
                        {
                            return (totalBytes, fileCount);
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

            try
            {
                foreach (var dir in Directory.EnumerateDirectories(current))
                {
                    try
                    {
                        if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) == 0)
                        {
                            pending.Push(dir);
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

    private static string BuildUserPrompt(string displayName, string path, string inventory)
    {
        return
            $"""
            请分析下面这个 Windows 路径的空间占用，判断哪些内容可能可以安全删除，哪些绝对不能删。

            显示名称：{displayName}
            完整路径：{path}

            以下是本地采样到的目录清单（可能因权限或采样上限不完整）：
            {inventory}

            请按如下结构用中文输出：
            1. 总体结论（是否建议清理、预计风险）
            2. 可考虑删除的内容（列出路径特征/子目录/文件类型，说明理由和风险等级：低/中/高）
            3. 不建议删除的内容（说明原因）
            4. 推荐操作步骤（优先卸载、清理缓存、还是手动转移）
            5. 特别提醒（如需要管理员权限、是否影响系统更新/Office/开发工具等）

            要求：
            - 不要给出“直接删除整个 Program Files 或 Windows 目录”这类危险建议
            - 对不确定的内容明确写“需人工确认”
            - 如果是 `C:\Program Files (x86)\Microsoft` 或类似系统组件目录，默认偏保守
            """;
    }

    private static async Task<string> CallChatCompletionsAsync(
        AiSettings settings,
        string userPrompt,
        CancellationToken cancellationToken)
    {
        var baseUrl = settings.ApiBaseUrl.Trim().TrimEnd('/');
        var endpoint = baseUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : $"{baseUrl}/chat/completions";

        var payload = new
        {
            model = settings.Model.Trim(),
            temperature = settings.Temperature,
            messages = new object[]
            {
                new
                {
                    role = "system",
                    content =
                        """
                        你是 Windows 磁盘清理助手。你只能基于提供的目录采样信息给出清理建议。
                        原则：
                        1. 安全第一，宁可漏删，不可误删。
                        2. 系统目录、运行中程序依赖文件、证书、授权、驱动程序、安装程序主体通常不可删。
                        3. 优先建议删除：临时文件、缓存、日志、崩溃转储、可重新下载的安装包、明确无用的旧版本残留。
                        4. 对 `Program Files`、`Program Files (x86)`、`Windows`、`System32` 下内容要特别保守。
                        5. 对于 Microsoft 相关目录：Edge/WebView2 运行时、Visual C++ 运行库、Shared、Common Files 通常不能直接删；只有明确的缓存、日志、旧安装包可考虑。
                        6. 输出使用简洁中文 Markdown。
                        """
                },
                new
                {
                    role = "user",
                    content = userPrompt
                }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey.Trim());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json");

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(settings.TimeoutSeconds, 15, 300)));

        using var response = await HttpClient.SendAsync(request, timeoutCts.Token);
        var responseText = await response.Content.ReadAsStringAsync(timeoutCts.Token);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"AI 接口调用失败（{(int)response.StatusCode}）：{TrimForError(responseText)}");
        }

        using var document = JsonDocument.Parse(responseText);
        if (document.RootElement.TryGetProperty("choices", out var choices)
            && choices.ValueKind == JsonValueKind.Array
            && choices.GetArrayLength() > 0)
        {
            var message = choices[0].GetProperty("message");
            if (message.TryGetProperty("content", out var contentElement))
            {
                var content = contentElement.GetString();
                if (!string.IsNullOrWhiteSpace(content))
                {
                    return content.Trim();
                }
            }
        }

        // 兼容部分网关直接返回 text 字段
        if (document.RootElement.TryGetProperty("output_text", out var outputText))
        {
            var text = outputText.GetString();
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text.Trim();
            }
        }

        throw new InvalidOperationException("AI 返回内容为空或格式无法解析。");
    }

    private static string TrimForError(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "无响应正文";
        }

        text = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return text.Length <= 400 ? text : text[..400] + "...";
    }
}
