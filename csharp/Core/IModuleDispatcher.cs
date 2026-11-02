using System.Threading.Tasks;

namespace UniverseDemo.Core;

/// <summary>
/// Khế ước phân phối và dispatch lệnh tới các Module trong Vũ trụ.
/// Cho phép các thành phần (như INestedModule, Clients) tham chiếu interface thay vì trói chặt vào class ModuleRegistry cụ thể.
/// </summary>
public interface IModuleDispatcher
{
    /// <summary>Dispatch lệnh đồng bộ.</summary>
    string Dispatch(string moduleName, string command, string[] args);

    /// <summary>Dispatch lệnh bất đồng bộ.</summary>
    Task<string> DispatchAsync(string moduleName, string command, string[] args);
}
