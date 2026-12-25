// The same order flow as a conventional modular monolith: contracts, one service per module, one table class per state.
namespace Conventional.Platform
{
    /// <summary>In-memory store with all-or-nothing transactions. A nested transaction joins the outer one.</summary>
    public sealed class Db
    {
        private Dictionary<string, long> _rows = [];
        private bool _open;

        public long Get(string key) => _rows.GetValueOrDefault(key);
        public void Add(string key, long delta) => _rows[key] = Get(key) + delta;

        public bool InTransaction(Func<bool> work)
        {
            if (_open) return work();
            var before = new Dictionary<string, long>(_rows);
            _open = true;
            try
            {
                var ok = work();
                if (!ok) _rows = before;
                return ok;
            }
            finally { _open = false; }
        }
    }

    public sealed class EventBus
    {
        private readonly List<Action<object>> _handlers = [];
        public void Subscribe(Action<object> handler) => _handlers.Add(handler);
        public void Publish(object message) => _handlers.ForEach(h => h(message));
    }

    public static class ClaimGuard
    {
        public static void Demand(IReadOnlySet<string> claims, string claim)
        {
            if (!claims.Contains(claim)) throw new UnauthorizedAccessException(claim);
        }
    }
}

namespace Conventional.Contracts
{
    public interface IStockApi
    {
        bool Reserve(int quantity);
        void Release(int quantity);
    }

    public interface IOrderApi
    {
        bool Create(int quantity, bool hasCredit);
    }

    public sealed record OrderCreated(int Quantity);
}

namespace Conventional.Base.Sales
{
    using Conventional.Contracts;
    using Conventional.Platform;

    public sealed class OrdersTable(Db db)
    {
        public void Insert(int quantity) => db.Add("orders", quantity);
    }

    public sealed class OrderService(Db db, IStockApi stock) : IOrderApi
    {
        private readonly OrdersTable _orders = new(db);

        public bool Create(int quantity, bool hasCredit) => db.InTransaction(() =>
        {
            if (!stock.Reserve(quantity)) return false;
            if (!hasCredit) return false;
            _orders.Insert(quantity);
            return true;
        });
    }
}

namespace Conventional.Base.Inventory
{
    using Conventional.Contracts;
    using Conventional.Platform;

    public sealed class StockTable(Db db)
    {
        public long OnHand => db.Get("stock");
        public void Change(int delta) => db.Add("stock", delta);
    }

    public sealed class StockService(Db db) : IStockApi
    {
        private readonly StockTable _stock = new(db);

        public bool Reserve(int quantity) => db.InTransaction(() =>
        {
            if (_stock.OnHand < quantity) return false;
            _stock.Change(-quantity);
            return true;
        });

        public void Release(int quantity) => db.InTransaction(() => { _stock.Change(quantity); return true; });
    }
}

namespace Conventional.Base.Hr
{
    using Conventional.Platform;

    public sealed class SalaryService
    {
        public string Read(IReadOnlySet<string> claims)
        {
            ClaimGuard.Demand(claims, "hr.read");
            return "salary";
        }
    }
}
