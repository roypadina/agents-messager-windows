namespace AgentsMessager;

/// <summary>An error with a text for the user or the agent. Two errors with the same text are equal.</summary>
public class AMError(string description) : Exception(description), IEquatable<AMError>
{
    public string Description => Message;
    public bool Equals(AMError? other) => other is not null && other.GetType() == GetType() && other.Message == Message;
    public override bool Equals(object? obj) => Equals(obj as AMError);
    public override int GetHashCode() => Message.GetHashCode(StringComparison.Ordinal);
    public override string ToString() => Message;
}
