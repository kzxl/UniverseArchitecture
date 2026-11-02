using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace UniverseDemo.Core;

/// <summary>
/// ModuleContext — Ngữ cảnh cho mỗi lần dispatch, đi qua middleware pipeline.
/// Chứa thông tin input/output + metadata.
/// v4.1 Hardened: Bổ sung StatusCode, IsSuccess, Exception, CorrelationId phục vụ Observability & Error Contracts.
/// </summary>
public sealed class ModuleContext
{
    /// <summary>Tên module đích.</summary>
    public required string ModuleName { get; init; }

    /// <summary>Command cần thực thi.</summary>
    public required string Command { get; init; }

    /// <summary>Tham số.</summary>
    public required string[] Args { get; init; }

    /// <summary>Kết quả sau khi execute.</summary>
    public string? Result { get; set; }

    /// <summary> Mã trạng thái thực thi (HTTP-style hoặc domain status code, default 200). </summary>
    public int StatusCode { get; set; } = 200;

    /// <summary> Đánh dấu thao tác có thành công hay không. </summary>
    public bool IsSuccess => StatusCode is >= 200 and < 300 && Exception == null;

    /// <summary> Exception nếu có phát sinh trong pipeline. </summary>
    public Exception? Exception { get; set; }

    /// <summary> Mã định danh trace correlation phục vụ Observability. </summary>
    public string CorrelationId { get; init; } = Guid.NewGuid().ToString("N");

    /// <summary> Metadata key-value (middleware có thể gắn thêm data). </summary>
    public Dictionary<string, object> Items { get; } = new();

    /// <summary> Các quyền/claims hiện tại của caller (Sandboxing). </summary>
    public HashSet<string> Claims { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary> Timestamp khi context được tạo. </summary>
    public DateTimeOffset Timestamp { get; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Lực hấp dẫn (Gravity) — Middleware tự động apply lên mọi dispatch.
/// Principle #7: Middleware = Gravity.
/// Chain of Responsibility pattern.
/// </summary>
public interface IMiddleware
{
    /// <summary>
    /// Xử lý context, gọi next() để chuyển tiếp xuống middleware kế tiếp.
    /// Không gọi next() = short-circuit (chặn pipeline).
    /// </summary>
    Task InvokeAsync(ModuleContext context, Func<Task> next);
}
