Console.WriteLine("Hello, World!");


var tasks = new List<TaskItem>
{
    new TaskItem { Title = "Task 1", Description = "Description for Task 1" },
    new TaskItem { Title = "Task 2", Description = "Description for Task 2" },
    new TaskItem { Title = "Task 3", Description = "Description for Task 3" }
};

tasks.Add(new TaskItem { Title = "Task 4", Description = "Description for Task 4" });
tasks.RemoveAt(1); // Remove the second task (Task 2)
TaskItem first = tasks.First(); // Get the first task (Task 1)

Console.WriteLine(tasks.Count);

foreach (var task in tasks)
{
    Console.WriteLine(task.Display);
}

// 客户 customer的操作
Customer customer1 = new Customer
{
    Name = "John Doe",
    Email = "john.doe@example.com"
};
Console.WriteLine(customer1.Display);

Customer customer2 = new Customer
{
    Name = "Jane Smith",
    Email = "jane.smith@example.com"
};
Console.WriteLine(customer2.Display);



var customerMap = new Dictionary<int, Customer>
{
    { 1, customer1 },
    { 2, customer2 }
};

Console.WriteLine(customerMap.TryGetValue(1, out Customer? foundCustomer1) ? foundCustomer1.Display : "Customer not found");
Console.WriteLine(customerMap.TryGetValue(2, out Customer? foundCustomer2) ? foundCustomer2.Display : "Customer not found");
Console.WriteLine(customerMap.TryGetValue(3, out Customer? foundCustomer3) ? foundCustomer3.Display : "Customer not found");

public class TaskItem
{
    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Display => $"{Title}: {Description}";
}

public class Customer
{
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Display => $"{Name} ({Email})";
}

