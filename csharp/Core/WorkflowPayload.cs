using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace UniverseDemo.Core
{
    /// <summary>
    /// Đọc payload của workflow, và giữ kiểu dữ liệu của payload khi lưu ra JSON rồi đọc lại.
    /// Kiểu đơn giản (chuỗi, số, bool, ngày giờ, Guid, byte[]) được khôi phục tự động sau crash.
    /// Kiểu khác được đọc lại thành <see cref="JsonElement"/>: dùng <see cref="Get{T}"/> để đọc trong mọi trường hợp.
    /// </summary>
    public static class WorkflowPayload
    {
        private const string Other = "Other";

        // Danh sách đóng: không bao giờ tạo type theo tên đọc từ file
        private static readonly Dictionary<string, Type> SimpleTypes = new[]
        {
            typeof(string), typeof(bool), typeof(char), typeof(byte), typeof(sbyte), typeof(short), typeof(ushort),
            typeof(int), typeof(uint), typeof(long), typeof(ulong), typeof(float), typeof(double), typeof(decimal),
            typeof(DateTime), typeof(DateTimeOffset), typeof(DateOnly), typeof(TimeOnly), typeof(TimeSpan),
            typeof(Guid), typeof(byte[])
        }.ToDictionary(t => t.Name);

        /// <summary>Đọc 1 giá trị theo kiểu T, kể cả object phức tạp sau khi resume.</summary>
        /// <exception cref="KeyNotFoundException">Không có key này.</exception>
        /// <exception cref="InvalidCastException">Giá trị có kiểu khác.</exception>
        public static T Get<T>(this Dictionary<string, object> payload, string key)
        {
            var value = payload[key];
            if (value is T typed) return typed;

            if (value is JsonElement json && json.Deserialize<T>() is { } restored)
            {
                payload[key] = restored; // các lần Get sau trả về cùng 1 object
                return restored;
            }

            throw new InvalidCastException($"Payload value '{key}' is {value?.GetType().Name ?? "null"}, not {typeof(T).Name}.");
        }

        internal static Dictionary<string, string> DescribeTypes(Dictionary<string, object> payload) =>
            payload.Where(p => p.Value != null).ToDictionary(
                p => p.Key,
                p => SimpleTypes.ContainsValue(p.Value.GetType()) ? p.Value.GetType().Name : Other);

        /// <summary>File của v4.1 không có types: chỉ khôi phục string và bool, vì số không cho biết kiểu gốc.</summary>
        internal static void RestoreTypes(Dictionary<string, object> payload, Dictionary<string, string>? types)
        {
            foreach (var (key, value) in payload.ToArray())
            {
                if (value is not JsonElement json) continue;

                var name = types?.GetValueOrDefault(key) ?? json.ValueKind switch
                {
                    JsonValueKind.String => nameof(String),
                    JsonValueKind.True or JsonValueKind.False => nameof(Boolean),
                    _ => Other
                };
                if (SimpleTypes.TryGetValue(name, out var type))
                    payload[key] = json.Deserialize(type)!;
            }
        }
    }
}
