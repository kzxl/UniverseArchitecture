// Each namespace contains only the types that one change adds or replaces. H2 and H3 change deployment, so H3 has no types.
namespace Conventional.H1.Sales
{
    using Conventional.Base.Sales;
    using Conventional.Contracts;
    using Conventional.Platform;

    public sealed class OrderService(Db db, EventBus bus) : IOrderApi
    {
        private readonly OrdersTable _orders = new(db);

        public bool Create(int quantity, bool hasCredit)
        {
            if (!hasCredit) return false;
            _orders.Insert(quantity);
            bus.Publish(new OrderCreated(quantity));
            return true;
        }
    }
}

namespace Conventional.H1.Inventory
{
    using Conventional.Contracts;
    using Conventional.Platform;

    public sealed class StockSubscriber
    {
        public StockSubscriber(EventBus bus, IStockApi stock) =>
            bus.Subscribe(m => { if (m is OrderCreated o) stock.Reserve(o.Quantity); });
    }
}

namespace Conventional.H2.Inventory
{
    using Conventional.Contracts;

    /// <summary>Stands for an HTTP client. The service behind it has its own process and store.</summary>
    public sealed class StockClient(IStockApi service) : IStockApi
    {
        public bool Reserve(int quantity) => service.Reserve(quantity);
        public void Release(int quantity) => service.Release(quantity);
    }
}

namespace Conventional.H4.Sales
{
    using Conventional.Base.Sales;
    using Conventional.Platform;

    public sealed class ImportService(Db db)
    {
        private readonly OrdersTable _orders = new(db);
        public void Import(int quantity) => _orders.Insert(quantity);
    }
}

namespace Conventional.H5.Hr
{
    public sealed class BonusService
    {
        public string Read(IReadOnlySet<string> claims) => $"bonus for a caller with {claims.Count} claims";
    }
}

namespace Conventional.H6.Returns
{
    using Conventional.Base.Inventory;
    using Conventional.Platform;

    public sealed class ReturnService(Db db)
    {
        private readonly StockTable _stock = new(db);
        public void Return(int quantity) => _stock.Change(quantity);
    }
}

namespace Conventional.H7.Sales
{
    using Conventional.Base.Hr;

    public sealed class CommissionService(SalaryService salaries)
    {
        public string Commission() => salaries.Read(new HashSet<string> { "hr.read" });
    }
}

namespace Conventional.H9.Sales
{
    using Conventional.Base.Sales;
    using Conventional.Contracts;
    using Conventional.Platform;

    /// <summary>Returns the stock when it refuses. A crash between the two stores still loses it.</summary>
    public sealed class OrderService(Db db, IStockApi stock) : IOrderApi
    {
        private readonly OrdersTable _orders = new(db);

        public bool Create(int quantity, bool hasCredit)
        {
            if (!stock.Reserve(quantity)) return false;
            if (!hasCredit)
            {
                stock.Release(quantity);
                return false;
            }
            return db.InTransaction(() => { _orders.Insert(quantity); return true; });
        }
    }
}

namespace Conventional.S2.Notifier
{
    using Conventional.Contracts;
    using Conventional.Platform;

    public sealed class Mailer
    {
        public int Sent { get; private set; }
        public Mailer(EventBus bus) => bus.Subscribe(m => { if (m is OrderCreated) Sent++; });
    }
}

namespace Conventional.S3.Reports
{
    public sealed class ReportService
    {
        public string Run() => "report";
    }
}

namespace Conventional.Composition
{
    using Conventional.Contracts;
    using Conventional.Platform;

    public sealed record App(IOrderApi Orders, Func<long> StockOnHand, Func<long> Ordered);

    /// <summary>Wires the application after each change, as its deployment would.</summary>
    public static class Root
    {
        public static App Build(string change, int initialStock)
        {
            var sales = new Db();
            var inventory = change is "H2" or "H3" or "H8" or "H9" or "S1" ? new Db() : sales;
            inventory.Add("stock", initialStock);
            IStockApi stock = new Base.Inventory.StockService(inventory);
            if (change is "H2" or "H9" or "S1") stock = new H2.Inventory.StockClient(stock);

            var bus = new EventBus();
            if (change == "H1") _ = new H1.Inventory.StockSubscriber(bus, stock);
            IOrderApi orders = change switch
            {
                "H1" => new H1.Sales.OrderService(sales, bus),
                "H9" or "S1" => new H9.Sales.OrderService(sales, stock), // S1 also needs a durable flow, which types do not show.
                _ => new Base.Sales.OrderService(sales, stock)
            };
            return new App(orders, () => inventory.Get("stock"), () => sales.Get("orders"));
        }
    }
}
