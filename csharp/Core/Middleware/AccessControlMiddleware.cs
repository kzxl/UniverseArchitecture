using System;
using System.Linq;
using System.Threading.Tasks;

namespace UniverseDemo.Core
{
    /// <summary>
    /// Middleware xác thực quyền hạn (Sandboxing).
    /// Đảm bảo Caller có đủ Claims để truy cập vào ISecureModule.
    /// Nested route ("hr.john"): kiểm tra policy của MỌI module trên đường đi, không chỉ module đầu tiên.
    /// v4.1 Hardened: Gán context.StatusCode = 403 bên cạnh chuỗi result, hỗ trợ structured inspection.
    /// </summary>
    public class AccessControlMiddleware : IMiddleware
    {
        private readonly ModuleRegistry _registry;

        public AccessControlMiddleware(ModuleRegistry registry)
        {
            _registry = registry;
        }

        public async Task InvokeAsync(ModuleContext context, Func<Task> next)
        {
            ModuleRegistry? registry = _registry;
            foreach (var segment in context.ModuleName.Split('.'))
            {
                if (registry == null || !registry.GetAll().TryGetValue(segment, out var module))
                    break;

                var missing = (module as ISecureModule)?.GetPolicy().RequiredClaims
                    .FirstOrDefault(claim => !context.Claims.Contains(claim));
                if (missing != null)
                {
                    var msg = $"Access Denied: Caller lacks claim '{missing}' to execute {context.Command} on module '{context.ModuleName}'.";
                    context.StatusCode = 403;
                    context.Result = $"[403 FORBIDDEN] {msg}";

                    // Short-circuit pipeline
                    return;
                }

                registry = (module as INestedModule)?.SubRegistry;
            }

            // Mọi thứ OK, đi tiếp qua các hành tinh khác
            await next().ConfigureAwait(false);
        }
    }
}
