namespace ConstraintStore;

public record Constraint(string Domain, string Namespace, string StreamId, string KeyName, string KeyValue, DateTime Expires);
