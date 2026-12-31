namespace App.Contracts;

public interface ICurrentUser
{
    string Name { get; }

    bool HasPermission(string permission);
}
