namespace App.Contracts;

/// <summary>
/// Báo cho module khác rằng một việc ĐÃ xảy ra. Lỗi của bên nhận không ảnh hưởng bên gửi.
/// Cần kết quả hoặc cần từ chối thì gọi service interface, không dùng event.
/// </summary>
public interface IEventPublisher
{
    void Publish<TEvent>(TEvent @event) where TEvent : class;
}
