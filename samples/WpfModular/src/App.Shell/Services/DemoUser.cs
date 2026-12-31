using App.Contracts;

namespace App.Shell.Services;

/// <summary>CHỈ dùng cho mẫu: có mọi quyền. App thật phải lấy user và quyền từ hệ thống đăng nhập.</summary>
public sealed class DemoUser : ICurrentUser
{
    public string Name => "demo";

    public bool HasPermission(string permission) => true;
}
