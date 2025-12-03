using ConstraintStore;
namespace DRC.ConstraintStore.Tests;
public class TestOptions : IConstraintStoreOptions
{
    public string ConnectionString { get; set; } = string.Empty;
    public string StoreName { get; set; } = "TestStore";
}
