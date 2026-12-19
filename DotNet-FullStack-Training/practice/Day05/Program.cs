Console.WriteLine("Hello, World!");

ITaskStore taskStore = new InMemoryTaskStore();

taskStore.AddTask(new TaskItem(1, "Task 1", false));
Console.WriteLine(taskStore.GetTaskById(2)?.DisplayText());

/**
 * 接口 interface 是一种抽象类型，它定义了一组方法和属性
 * 但不提供具体的实现。接口可以被类或结构体实现，从而实现多态性和代码的解耦。
 */

public class TaskItem
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsCompleted { get; set; }

    public TaskItem(int id, string name, bool isCompleted)
    {
        Id = id;
        Name = name;
        IsCompleted = isCompleted;
    }

    public string DisplayText()
    {
        return $"Task ID: {Id}, Name: {Name}, Completed: {IsCompleted}";
    }
}

public interface ITaskStore
{
    TaskItem? GetTaskById(int id);
    void AddTask(TaskItem task);
    bool RemoveTask(int id);
    int GetTaskCount();
    IEnumerable<TaskItem> GetAllTasks();
}

public class InMemoryTaskStore : ITaskStore
{
    private readonly List<TaskItem> _tasks = new List<TaskItem>();
    public TaskItem? GetTaskById(int id)
    {
        if (id <= 0)
        {
            throw new ArgumentException("Task ID must be greater than zero.", nameof(id));
        }
        // 不存在
        if (!_tasks.Any(t => t.Id == id))
        {
            return null;
            //throw new KeyNotFoundException($"Task with ID {id} not found.");
        }
        return _tasks.FirstOrDefault(t => t.Id == id);
    }
    public void AddTask(TaskItem task)
    {
        _tasks.Add(task);
    }
    public int GetTaskCount()
    {
        return _tasks.Count;
    }
    public bool RemoveTask(int id)
    {
        var task = GetTaskById(id);
        if (task != null)
        {
            _tasks.Remove(task);
            return true;
        }
        return false;
    }
    public IEnumerable<TaskItem> GetAllTasks()
    {
        return _tasks;
    }
}
