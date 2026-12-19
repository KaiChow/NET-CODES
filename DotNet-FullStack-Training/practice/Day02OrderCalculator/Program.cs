Console.WriteLine("Hello, World!");
// 局部函数：写在顶层语句之后，编译器仍把它当作 Main 内的局部函数
static decimal CalculateLineAmount(decimal unitPrice, int quantity)
{
    if (quantity < 0)
        throw new ArgumentOutOfRangeException(nameof(quantity), "数量不能为负数");
    if (unitPrice < 0)
        throw new ArgumentOutOfRangeException(nameof(unitPrice), "单价不能为负数");

    return unitPrice * quantity;   // 走到这里，输入一定合法
}

var quantity1 = Console.ReadLine();
var unitPrice1 = Console.ReadLine(); 
try
{
    if (!decimal.TryParse(unitPrice1, out decimal unitPriceValue))
        throw new ArgumentOutOfRangeException(nameof(unitPrice1), "单价输入无效");
    if (!int.TryParse(quantity1, out int quantityValue))
        throw new ArgumentOutOfRangeException(nameof(quantity1), "数量输入无效");
         
    Console.WriteLine($"单价：{unitPrice1}, 数量：{quantity1}, 总金额：{CalculateLineAmount(unitPriceValue, quantityValue )}");
}
catch (ArgumentOutOfRangeException ex)
{
    Console.WriteLine($"输入错误：{ex.Message}");
}