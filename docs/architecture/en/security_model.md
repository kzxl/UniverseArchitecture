# Security & Threat Model
**Project**: Universe Architecture v3.0

## 1. Security Goal
Prevent the domino effect: "A failing or compromised module must not impact other modules or the core registry."

## 2. Attack Surface
- Dispatching unauthorized commands to sensitive modules.
- Eavesdropping or spoofing events on the Event Bus.
- Bypassing the Middleware.

## 3. Sandboxing & Access Control List (ACL)
Universe Architecture introduces `ISecureModule`, requiring modules to declare their Security Policies.
An `AccessControlMiddleware` (a Gravity handler) checks if the caller (`Principal`) possesses the `RequiredClaims` for the target module. This blocks unauthorized execution at the perimeter.

For a nested route such as `hr.john`, the middleware of the root registry runs first, and then the middleware of each nested registry. `AccessControlMiddleware` checks the policy of every module on the route. The nested registry receives a copy of the claims of the caller.

**Limits**:
- The host must set `context.Claims` in a middleware that runs before `AccessControlMiddleware`.
- Code that has a reference to a module or to its `SubRegistry` can call it directly. The middleware of the levels above does not run for such a call.
- `AllowedPublishes` and `AllowedSubscribes` are declared, but the engine does not check them.

Furthermore, **Nested Registries** allow inserting **Local Middlewares**, establishing Secure Enclaves (e.g., all `hr.*` commands require HR permissions, regardless of outer network status).

## 4. Data Sovereignty
Rule #6: "Every galaxy has its own star system."
Modules must **never** reference the Database Context of another Module.
By enforcing physical DB schema separation, SQL Injection or data leaks in Module A are strictly contained, protecting the rest of the application.
