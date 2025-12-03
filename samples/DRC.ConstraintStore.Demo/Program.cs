using System;
using System.Threading.Tasks;
using ConstraintStore;
using DRC.ConstraintStore.Sqlite;

namespace DRC.ConstraintStore.Demo
{
    public class DemoOptions : IConstraintStoreOptions
    {
        public string ConnectionString { get; set; } = "Data Source=demo_constraints.db;";
        public string StoreName { get; set; } = "DemoStore";
    }

    public static class Program
    {
        public static async Task Main(string[] args)
        {
            var options = new DemoOptions();
            var factory = new SqliteConnectionFactory<DemoOptions>(options);
            var initializer = new SqliteSchemaInitializer<DemoOptions>(factory, options);

            Console.WriteLine("Initializing schema (SQLite)...");
            await initializer.EnsureSchemaCreatedAsync();

            var store = new SqliteConstraintStore<DemoOptions>(factory, options);

            var domain = "example.com";
            var ns = "default";
            var streamId = "stream-1";
            var keyType = "username";
            var key = "alice";
            var ttl = TimeSpan.FromSeconds(30);

            Console.WriteLine($"Attempting to reserve key '{key}'...");
            var reserved = await store.TryReserve(domain, ns, streamId, keyType, key, ttl);
            Console.WriteLine(reserved ? "Reserved successfully." : "Failed to reserve.");

            Console.WriteLine("Listing constraints:");
            var list = await store.ListConstraintsAsync();
            foreach (var c in list)
            {
                Console.WriteLine($"- {c.Domain} / {c.Namespace} / {c.StreamId} / {c.KeyName} / {c.KeyValue} (expires {c.Expires})");
            }

            if (reserved)
            {
                Console.WriteLine("Confirming reservation (making permanent)...");
                await store.Confirm(domain, ns, streamId, keyType);

                Console.WriteLine("Releasing reservation...");
                await store.Release(domain, ns, streamId, keyType);

                Console.WriteLine("Listing constraints after release:");
                var list2 = await store.ListConstraintsAsync();
                foreach (var c in list2)
                {
                    Console.WriteLine($"- {c.Domain} / {c.Namespace} / {c.StreamId} / {c.KeyName} / {c.KeyValue} (expires {c.Expires})");
                }
            }

            Console.WriteLine("Demo finished.");
        }
    }
}
