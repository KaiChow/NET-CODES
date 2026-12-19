Console.WriteLine("Hello, World!");

var customer1 = new Customer(1, "John Doe", "john.doe@example.com");

var customer2 = new Customer(2, "Jane Smith", "jane.smith@example.com");

Console.WriteLine($"Customer 1: {customer1.Name} ({customer1.Email})");
Console.WriteLine($"Customer 2: {customer2.Name} ({customer2.Email})");

var order1 = new Order(1, customer1, 100.50m);
var order2 = new Order(2, customer2, 200.75m);

Console.WriteLine(order1.DisplayText);
Console.WriteLine(order2.DisplayText);
decimal totalAmount = CaculateSum(order1.Amount, order2.Amount);
// 人民币  C6,保留6位小数
Console.WriteLine($"Total Amount: {totalAmount:C6}");
decimal CaculateSum(decimal a, decimal b)
{
    if (a < 0 || b < 0)
    {
        throw new ArgumentOutOfRangeException("Both numbers must be non-negative.");
    }
    return a + b;
}
public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;

    public string? Email { get; set; }

    public Customer() { }

    public Customer(int id, string name, string? email = null)
    {
        if (id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(id), "Id must be greater than zero.");
        }
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Name cannot be null or whitespace.", nameof(name));
        }
        Id = id;
        Name = name;
        Email = email;
    }

}



public class TaskItem
{
    private int _id;
    public int Id { get => _id; private set => _id = value; }
    public string Title { get; set; } = string.Empty;
    public decimal EstimateHours { get; init; }
    public string DisplayText => $"{Id}: {Title} ({EstimateHours} hours)";

    public DateTime DuteTime = DateTime.Now.AddDays(7);
}

public class Order
{
    public int Id { get; set; }
    public Customer Customer { get; set; } = new Customer();
    public decimal Amount { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public string DisplayText => $"Order {Id} for {Customer.Name} ({Customer.Email}) - Amount: {Amount:C}";
    public Order() { }
    public Order(int id, Customer customer,decimal amount)
    {
        if (id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(id), "Id must be greater than zero.");
        }
        if (customer == null)
        {
            throw new ArgumentNullException(nameof(customer), "Customer cannot be null.");
        }
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be a non-negative value.");
        }
        Id = id;
        Customer = customer;
        Amount = amount;
    }
}



