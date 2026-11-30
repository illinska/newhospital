using System.Runtime.CompilerServices;
using System.Text;

// Щоб українські літери з Console.WriteLine коректно виводились під час тестів
static class TestSetup
{
    [ModuleInitializer]
    public static void Init()
    {
        Console.OutputEncoding = Encoding.UTF8;
    }
}
