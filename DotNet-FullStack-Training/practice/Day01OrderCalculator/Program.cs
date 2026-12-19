Console.WriteLine("Hello, World!");

double db1 = 0.1;
double db2 = 0.2;
double db3 = db1 + db2;
Console.Write(db3);
decimal d1 = 0.1m;
decimal d2 = 0.2m;
decimal d3 = d1 + d2;
Console.WriteLine($"decimal：{d3}");
decimal total = 0m;
int[] list1 = [1, 2, 3, 4, -1, -3];
foreach (int x in list1)
{

    if (x > 3)
    {
        Console.WriteLine($"当前值是:{x} 符合条件 {x * d1}");
        total += x * d1;
    }
    else if (x < 0)
    {
        Console.WriteLine($"当前值是:{x} 负数不符合条件");
    }
    else
    {
        Console.WriteLine($"当前值是:{x}不符合条件 {x * d2}");
        total += x * d2;

    }
}


Console.WriteLine($"最后的数据是统计是:{total}");