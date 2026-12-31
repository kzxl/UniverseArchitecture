namespace App.Contracts;

/// <summary>
/// ViewModel của một màn hình. Mỗi lần mở có DI scope riêng, scope bị dispose sau <see cref="CloseAsync"/>.
/// Mọi method được gọi trên UI thread.
/// </summary>
public interface IScreen
{
    /// <summary>Gọi sau khi màn hình đã hiện, nên có thể tải dữ liệu lâu ở đây.</summary>
    Task OpenAsync();

    /// <summary>Trả false để giữ người dùng ở lại, ví dụ khi còn dữ liệu chưa lưu.</summary>
    Task<bool> CanCloseAsync();

    /// <summary>Hủy và chờ việc đang chạy. Khi task xong, màn hình không được dùng service của scope nữa.</summary>
    Task CloseAsync();
}

/// <summary>Màn hình cần tham số để mở, ví dụ id của đơn hàng.</summary>
public interface IScreen<in TArgs> : IScreen
{
    /// <summary>Gọi đúng 1 lần, trước khi màn hình hiện và trước <see cref="IScreen.OpenAsync"/>. Chỉ gán giá trị, không tải dữ liệu.</summary>
    void Initialize(TArgs args);
}
