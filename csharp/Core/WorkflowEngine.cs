using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace UniverseDemo.Core
{
    /// <summary>
    /// Workflow Engine — Chạy steps tuần tự, persist checkpoint sau mỗi bước.
    /// Hỗ trợ Resume (tiếp tục từ bước bị crash) và Compensate (rollback ngược).
    /// Chỉ lần chạy bị crash mới được resume; lần chạy đã kết thúc không ảnh hưởng tới lần sau.
    /// </summary>
    public sealed class WorkflowEngine
    {
        // State files đang được dùng trong process này
        private static readonly ConcurrentDictionary<string, byte> Active = new(StringComparer.OrdinalIgnoreCase);

        private static readonly JsonSerializerOptions StateFormat = new() { WriteIndented = true };

        private readonly string _stateDir;

        public WorkflowEngine(string stateDirectory = "workflow_state")
        {
            _stateDir = Path.GetFullPath(stateDirectory);
            if (!Directory.Exists(_stateDir))
                Directory.CreateDirectory(_stateDir);
        }

        /// <summary>
        /// Resume lần chạy bị crash; nếu lần trước đã kết thúc (Completed/Failed) thì chạy mới từ đầu.
        /// Mỗi thời điểm chỉ 1 lần chạy cho mỗi workflow name. Nhiều đơn song song → dùng overload có instanceId.
        /// </summary>
        /// <exception cref="InvalidOperationException">Workflow này đang chạy.</exception>
        /// <exception cref="InvalidDataException">State file bị hỏng. Kiểm tra các bước đã chạy rồi mới ClearState.</exception>
        public Task<WorkflowState> RunAsync(IWorkflowModule workflow) => RunExclusiveAsync(workflow, null);

        /// <summary>
        /// Chạy 1 instance của workflow (ví dụ: 1 đơn hàng), độc lập với các instance khác.
        /// Instance đã kết thúc không chạy lại: trả về state đã lưu. Muốn thử lại → id mới, hoặc ClearState.
        /// </summary>
        /// <param name="workflow">Workflow cần chạy.</param>
        /// <param name="instanceId">Chữ cái, chữ số, '-' và '_'. Không phân biệt hoa thường.</param>
        /// <exception cref="InvalidOperationException">Instance này đang chạy.</exception>
        /// <exception cref="InvalidDataException">State file bị hỏng. Kiểm tra các bước đã chạy rồi mới ClearState.</exception>
        public Task<WorkflowState> RunAsync(IWorkflowModule workflow, string instanceId)
        {
            ArgumentNullException.ThrowIfNull(instanceId);
            return RunExclusiveAsync(workflow, instanceId);
        }

        private async Task<WorkflowState> RunExclusiveAsync(IWorkflowModule workflow, string? instanceId)
        {
            var path = StatePath(workflow.Name, instanceId);
            if (!Active.TryAdd(path, 0))
                throw new InvalidOperationException(instanceId == null
                    ? $"Workflow '{workflow.Name}' is already running. Use an instance id to run it in parallel."
                    : $"Workflow '{workflow.Name}' instance '{instanceId}' is already running.");
            try
            {
                return await RunCoreAsync(workflow, instanceId).ConfigureAwait(false);
            }
            finally
            {
                Active.TryRemove(path, out _);
            }
        }

        private async Task<WorkflowState> RunCoreAsync(IWorkflowModule workflow, string? instanceId)
        {
            var steps = workflow.DefineSteps();
            var saved = LoadState(workflow.Name, instanceId);
            if (saved != null && IsFinished(saved))
            {
                if (instanceId != null) return saved;
                saved = null;
            }

            if (saved != null && (!IsStep(saved.CurrentStepIndex) || (saved.CompensationIndex is int undo && !IsStep(undo))))
                throw Damaged(StatePath(workflow.Name, instanceId), $"it points to a step that is not one of the {steps.Count} steps");

            bool IsStep(int index) => index >= 0 && index < steps.Count;

            var state = saved ?? new WorkflowState
            {
                WorkflowName = workflow.Name,
                InstanceId = instanceId,
                StartedAt = DateTimeOffset.UtcNow,
                Status = WorkflowStatus.Running
            };

            // Crash giữa lúc rollback → rollback tiếp, không bao giờ chạy tới
            if (state.CompensationIndex is int pending)
            {
                await CompensateAsync(steps, state, pending);
                return state;
            }

            // Resume? Log it
            if (state.CurrentStepIndex > 0 && state.Status == WorkflowStatus.Running)
                Console.WriteLine($"  🔄 Resuming '{workflow.Name}' from step {state.CurrentStepIndex} ({steps[state.CurrentStepIndex].Name})");

            state.Status = WorkflowStatus.Running;

            for (int i = state.CurrentStepIndex; i < steps.Count; i++)
            {
                var step = steps[i];
                state.CurrentStepIndex = i;
                SaveState(state); // Checkpoint TRƯỚC khi chạy

                Console.WriteLine($"  ▶ Step {i + 1}/{steps.Count}: {step.Name}...");

                try
                {
                    var success = await step.Execute(state.Payload);
                    if (!success)
                    {
                        state.ErrorMessage = $"Step '{step.Name}' returned failure.";
                        Console.WriteLine($"  ❌ Step '{step.Name}' failed. Starting compensation...");
                        await CompensateAsync(steps, state, i);
                        return state;
                    }

                    state.CompletedSteps.Add(step.Name);
                    Console.WriteLine($"  ✅ Step '{step.Name}' completed.");
                }
                catch (Exception ex)
                {
                    state.ErrorMessage = ex.Message;
                    Console.WriteLine($"  💥 Step '{step.Name}' threw: {ex.Message}");
                    await CompensateAsync(steps, state, i);
                    return state;
                }
            }

            state.Status = WorkflowStatus.Completed;
            state.CompletedAt = DateTimeOffset.UtcNow;
            SaveState(state);
            Console.WriteLine($"  🎉 Workflow '{workflow.Name}' completed successfully!");
            return state;
        }

        /// <summary>
        /// Lần chạy đã kết thúc. v4.1 lưu lần chạy đã rollback xong là Compensating mà không có CompensationIndex.
        /// </summary>
        private static bool IsFinished(WorkflowState state) =>
            state.Status is WorkflowStatus.Completed or WorkflowStatus.Failed
            || (state.Status == WorkflowStatus.Compensating && state.CompensationIndex == null);

        /// <summary>
        /// Rollback ngược từ step hiện tại về step 0, persist checkpoint trước mỗi bước.
        /// Trạng thái cuối là Failed; bước rollback bị lỗi được ghi vào ErrorMessage.
        /// </summary>
        private async Task CompensateAsync(IReadOnlyList<WorkflowStep> steps, WorkflowState state, int failedIndex)
        {
            state.Status = WorkflowStatus.Compensating;
            Console.WriteLine($"  ⏪ Compensating from step {failedIndex} backwards...");

            for (int i = failedIndex; i >= 0; i--)
            {
                var step = steps[i];
                state.CompensationIndex = i;
                SaveState(state);
                if (step.Compensate != null)
                {
                    Console.WriteLine($"  ↩️  Compensating: {step.Name}...");
                    try
                    {
                        await step.Compensate(state.Payload);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"  ⚠️  Compensation for '{step.Name}' failed: {ex.Message}");
                        state.ErrorMessage += $" Compensation for '{step.Name}' failed: {ex.Message}";
                    }
                }
            }

            state.CompensationIndex = null;
            state.Status = WorkflowStatus.Failed;
            SaveState(state);
        }

        /// <summary>Không có instance id: "{name}.json" như v4.1. Có instance id: "{name}/{id}.json".</summary>
        private string StatePath(string workflowName, string? instanceId)
        {
            if (instanceId == null)
                return Path.Combine(_stateDir, $"{workflowName}.json");

            if (instanceId.Length == 0 || !instanceId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
                throw new ArgumentException("Instance id must contain only letters, digits, '-' and '_'.", nameof(instanceId));
            return Path.Combine(_stateDir, workflowName, $"{instanceId.ToLowerInvariant()}.json");
        }

        /// <summary>
        /// Null chỉ khi không có file. File hỏng hoặc không đọc được → exception: chạy lại từ đầu
        /// có thể lặp lại bước đã xong (ví dụ: thanh toán hai lần).
        /// </summary>
        private WorkflowState? LoadState(string workflowName, string? instanceId)
        {
            var path = StatePath(workflowName, instanceId);
            if (!File.Exists(path)) return null;

            var json = File.ReadAllText(path);
            try
            {
                var state = JsonSerializer.Deserialize<WorkflowState>(json);
                if (state is not { Payload: not null, CompletedSteps: not null }
                    || !Enum.IsDefined(state.Status)
                    || !string.Equals(state.WorkflowName, workflowName, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(state.InstanceId, instanceId, StringComparison.OrdinalIgnoreCase))
                    throw Damaged(path, "it is not a state of this workflow");

                WorkflowPayload.RestoreTypes(state.Payload, state.PayloadTypes);
                return state;
            }
            catch (JsonException ex)
            {
                throw Damaged(path, ex.Message, ex);
            }
        }

        private static InvalidDataException Damaged(string path, string reason, Exception? inner = null) =>
            new($"Workflow state '{path}' cannot be used: {reason}. "
                + "Check which steps already ran, and then call ClearState to start again.", inner);

        /// <summary>
        /// Ghi file tạm rồi đổi tên: crash giữa chừng vẫn còn nguyên checkpoint trước đó.
        /// </summary>
        private void SaveState(WorkflowState state)
        {
            var path = StatePath(state.WorkflowName, state.InstanceId);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            state.PayloadTypes = WorkflowPayload.DescribeTypes(state.Payload);

            var temp = path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, state, StateFormat);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }

        /// <summary>Xóa state file (reset workflow).</summary>
        public void ClearState(string workflowName) => DeleteState(workflowName, null);

        /// <summary>Xóa state file của 1 instance.</summary>
        public void ClearState(string workflowName, string instanceId)
        {
            ArgumentNullException.ThrowIfNull(instanceId);
            DeleteState(workflowName, instanceId);
        }

        private void DeleteState(string workflowName, string? instanceId)
        {
            var path = StatePath(workflowName, instanceId);
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp");
        }
    }
}
