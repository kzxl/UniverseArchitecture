# WPF Modular Sample

## What it shows

This sample is a modular monolith WPF app. Each feature keeps its MVVM views and view models in a WPF project, with business rules in a separate `*.Core` project. The sample has one module: Sales.

The app does not use the engine in `csharp/`. That engine routes text commands. This WPF app uses typed service interfaces, such as `IOrderService`, instead.

## Run and test

Run these commands from `samples/WpfModular` on Windows with the .NET 9 SDK installed:

```powershell
dotnet run --project src/App.Shell
dotnet test
```

`global.json` selects SDK `9.0.300` and allows later feature-band SDKs in the 9.0 line.

## Projects

| Project | Target framework | May reference |
| --- | --- | --- |
| `App.Contracts` | `net9.0` | `Microsoft.Extensions.DependencyInjection.Abstractions` |
| `Sales.Contracts` | `net9.0` | Nothing |
| `Sales.Core` | `net9.0` | `App.Contracts`, `Sales.Contracts`, `*.Contracts` of other modules |
| `Sales.Wpf` | `net9.0-windows` | `App.Contracts`, `Sales.Core`, `*.Contracts` of other modules, `CommunityToolkit.Mvvm` |
| `App.Shell` | `net9.0-windows` | `App.Contracts`, module WPF projects, module `*.Contracts`, `CommunityToolkit.Mvvm`, `Microsoft.Extensions.Hosting` |
| `WpfModular.Tests` | `net9.0-windows` | `App.Shell`, `Microsoft.NET.Test.Sdk`, xUnit packages |

The shell is the composition root. It references module WPF projects. A module WPF project references its core and the shared contracts. Core projects target plain `net9.0` and do not reference WPF.

The two contract levels have different contents:

- `App.Contracts` holds infrastructure only: screens, navigation, dialogs, events, the current user. It does not know any module.
- `<Module>.Contracts` holds the events and interfaces that one module offers to other modules. It is the only part of a module that other modules may reference.

`ArchitectureTests` checks these rules for every module in `ModuleCatalog`. The shell reads `OrderPlaced` from `Sales.Contracts` as an example of a consumer.

## Feature folders

Inside a module, folders follow the features and not the technical layers. The view and the view model of a screen are in one folder.

```text
Sales.Contracts/          OrderPlaced
Sales.Core/Orders/        Order, OrderRules, IOrderService, OrderService, ...
Sales.Wpf/Orders/List/    OrderListView, OrderListViewModel
Sales.Wpf/Orders/Edit/    OrderEditView, OrderEditViewModel, OrderEditArgs
```

One feature uses one namespace, for example `Sales.Wpf.Orders`. The `List` and `Edit` folders do not add a namespace.

## Screen lifecycle

A screen view model implements `IScreen`. Navigation creates one dependency injection scope for each screen instance, resolves that screen in the scope, and disposes the scope when the screen closes.

- `OpenAsync()` runs after the screen becomes current. Use it to load data.
- `CanCloseAsync()` can return `false` to keep the screen open.
- `CloseAsync()` stops and awaits work that uses scoped services. Navigation then disposes the scope.

The shell maps a screen view model to a view with the module's WPF data templates.

A screen that needs arguments implements `IScreen<TArgs>`. The compiler checks the type of the arguments:

```csharp
navigation.NavigateAsync<OrderListViewModel>();
navigation.NavigateAsync<OrderEditViewModel, OrderEditArgs>(new OrderEditArgs(order.Id));
```

Navigation calls `Initialize(args)` before it shows the screen. If you open such a screen without arguments, navigation throws an exception. Use a record for the arguments, because the menu compares them to find the active item.

## Rules to keep

- Put business rules in `*.Core`. Keep WPF out of core projects.
- Make view models call typed service interfaces. Keep storage and authorization behind those interfaces.
- Use a service decorator for authorization. `AuthorizedOrderService` checks permissions around `IOrderService`; it fills the middleware role used by the engine.
- Publish events only to report facts that already happened. Call a service when the caller needs a result or needs the operation to be refused.
- Keep screen work within its screen scope. Finish or cancel work before `CloseAsync()` returns.

## Add a module

1. Create a module `*.Core` project targeting `net9.0`. Put its rules and typed service implementation there.
2. Create a module WPF project targeting `net9.0-windows`. Reference `App.Contracts` and the module's core project.
3. Add a `*.Contracts` project only when another module needs an event or an interface from this module.
4. Implement `IDesktopModule`. Register services and scoped screen view models, list navigation items, and provide the view resource dictionary.
5. Add the module project reference to `App.Shell` and add the module to `ModuleCatalog.All`.
6. Add tests for the module's core behavior.

## Limits and production target

- Orders use an in-memory repository. New orders are lost when the app exits.
- `DemoUser` grants every permission. Replace it with the real authenticated user and permission source.
- The sample has one module: Sales.
- Two users can edit the same order, and the last save wins. A real product needs a version check.
- .NET 9 support ended on 2026-11-10, the same date as .NET 8. Use .NET 10 for a real product. Change each `TargetFramework`, update `global.json`, and update the centrally managed `9.0.x` Microsoft.Extensions package versions to compatible versions.
