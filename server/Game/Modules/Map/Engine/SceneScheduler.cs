namespace Game.Modules.Map.Engine;

/// <summary>MapActor 50ms 单线程优先队列调度器（驱动前摇/弹道/引导/陷阱/延迟事件，支持精确取消）</summary>
public sealed class SceneScheduler
{
    private sealed class ScheduledTask
    {
        public long TaskId { get; init; }
        public long ExecuteAtMillis { get; init; }
        public Action Callback { get; init; } = null!;
        public bool Cancelled { get; set; }
    }

    private readonly PriorityQueue<ScheduledTask, long> _queue = new();
    private readonly Dictionary<long, ScheduledTask> _activeTasks = new();
    private long _nextTaskId = 1L;

    public long ScheduleAt(long executeAtMillis, Action callback)
    {
        var taskId = _nextTaskId++;
        var scheduledTask = new ScheduledTask
        {
            TaskId = taskId,
            ExecuteAtMillis = executeAtMillis,
            Callback = callback
        };
        _activeTasks[taskId] = scheduledTask;
        _queue.Enqueue(scheduledTask, executeAtMillis);
        return taskId;
    }

    public void Cancel(long taskId)
    {
        if (taskId > 0L && _activeTasks.Remove(taskId, out var scheduledTask))
        {
            scheduledTask.Cancelled = true;
        }
    }

    public void Tick(long nowMillis)
    {
        while (_queue.TryPeek(out var nextTask, out var executeAt) && executeAt <= nowMillis)
        {
            _queue.Dequeue();
            if (nextTask.Cancelled)
            {
                continue;
            }
            _activeTasks.Remove(nextTask.TaskId);
            try
            {
                nextTask.Callback();
            }
            catch (Exception exception)
            {
                Serilog.Log.Warning(exception, "SceneScheduler 回调执行异常: taskId={TaskId}", nextTask.TaskId);
            }
        }
    }

    public void Clear()
    {
        _queue.Clear();
        _activeTasks.Clear();
    }
}
