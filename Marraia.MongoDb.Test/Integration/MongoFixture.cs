using Marraia.MongoDb.Configurations;
using Marraia.MongoDb.Repositories.Context;
using Marraia.MongoDb.Repositories.Interfaces;
using Testcontainers.MongoDb;

namespace Marraia.MongoDb.Test.Integration
{
    /// <summary>
    /// Sobe um MongoDb real (replica set de um nó, para permitir transações) via Testcontainers,
    /// uma vez para todos os testes de integração.
    /// Sem Docker disponível, os testes são ignorados (Skip).
    /// </summary>
    public sealed class MongoFixture : IAsyncLifetime
    {
        private MongoDbContainer? _container;

        public string? ConnectionString { get; private set; }
        public string? UnavailableReason { get; private set; }

        public async Task InitializeAsync()
        {
            try
            {
                _container = new MongoDbBuilder("mongo:8.0")
                    .WithReplicaSet("rs0") // transações exigem replica set
                    .Build();
                await _container.StartAsync();
                ConnectionString = _container.GetConnectionString();
            }
            catch (Exception ex)
            {
                UnavailableReason = $"Docker/MongoDb indisponível: {ex.GetType().Name}: {ex.Message}";
            }
        }

        public async Task DisposeAsync()
        {
            if (_container != null)
                await _container.DisposeAsync();
        }

        /// <summary>Nome de database novo, para isolar cada teste.</summary>
        public static string NewDatabaseName() => "t_" + Guid.NewGuid().ToString("N");

        /// <summary>Contexto num database novo, para isolar cada teste.</summary>
        public IMongoContext CreateContext()
        {
            Skip.If(ConnectionString is null, UnavailableReason);

            return new MongoContext(new MongoDbOptions
            {
                ConnectionString = ConnectionString,
                Database = NewDatabaseName()
            });
        }
    }

    [CollectionDefinition(Name)]
    public class MongoCollection : ICollectionFixture<MongoFixture>
    {
        public const string Name = "MongoDb";
    }
}
