# Law Kernel Prototype

Research code for the [Law Kernel specification](../../docs/specification/law-kernel.md). It is not a library for production, and the v4.1 engine does not use it.

## Contents

| Folder | Purpose |
| :--- | :--- |
| `src/` | Model, checker, and reference runtime on SQLite |
| `demo/` | An order flow in separate processes, the kill lab, and the benchmark |
| `conventional/` | The same flow as a conventional modular monolith, for comparison |
| `tests/` | Kernel, outbox, and omission tests, the comparison, and the kill lab |

## Commands

You need the .NET 10 SDK. Run the commands from this folder.

```powershell
dotnet test tests --filter "Category!=Lab"           # fast tests, some seconds
dotnet test tests --filter "Category=Lab"            # kill lab, more than one minute
dotnet run --project demo -- evidence                # table of all interaction classes
dotnet run -c Release --project demo -- bench        # cost
```

The lab starts and kills its own worker processes. It uses temporary folders and deletes them.

## Example

```csharp
var shop = new Unit("shop")
{
    Laws = new() { Invariants = [new("order-has-stock", "shop.sales.orders", "shop.inventory.stock", Strength.Strict)] },
    Children =
    [
        new("sales") { Operations = [new("create-order") { Writes = ["shop.sales.orders"], Uses = [new("shop.inventory/reserve", Interaction.Call)] }] },
        new("inventory") { Operations = [new("reserve") { Writes = ["shop.inventory.stock"] }] }
    ]
};

new Checker(shop).Check(new Placement());   // No violation: one process and one store.

new Checker(shop).Check(new Placement       // Refused: a call to another process cannot keep a Strict law.
{
    Hosts = new Dictionary<string, string> { ["shop.inventory"] = "warehouse" }
});
```

See the [experiment report](../../docs/research/law-kernel-experiment.md) for the results and limits.
