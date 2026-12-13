using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using FluentAssertions;
using Marraia.MongoDb.Configurations;
using Marraia.MongoDb.Diagnostics;
using Marraia.MongoDb.Repositories.Interfaces;
using Marraia.MongoDb.Test.Comum;
using Marraia.MongoDb.Test.Comum.Entities;
using Marraia.MongoDb.UoW;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Marraia.MongoDb.Test.Integration
{
    [Collection(MongoCollection.Name)]
    public class IndexAndTelemetryIntegrationTests
    {
        private readonly MongoFixture _fixture;

        public IndexAndTelemetryIntegrationTests(MongoFixture fixture) => _fixture = fixture;

        [SkippableFact]
        public async Task EnsureMongoIndexesAsync_cria_os_indices_registrados_e_e_idempotente()
        {
            Skip.If(_fixture.ConnectionString is null, _fixture.UnavailableReason);

            var services = new ServiceCollection();
            services.AddMongoDb(_fixture.ConnectionString!, MongoFixture.NewDatabaseName());
            services.AddMongoIndex<PersonTest>(k => k.Ascending(p => p.Name),
                                               new CreateIndexOptions<PersonTest> { Unique = true, Name = "ux_name" });
            services.AddMongoIndex<ProductTest>(k => k.Ascending(p => p.Title).Descending(p => p.Price));
            await using var provider = services.BuildServiceProvider();

            var names = await provider.EnsureMongoIndexesAsync();
            await provider.EnsureMongoIndexesAsync(); // segunda chamada não falha

            names.Should().Equal("ux_name", "Title_1_Price_-1");

            var context = provider.GetRequiredService<IMongoContext>();
            var productIndexes = await (await context.Database.GetCollection<BsonDocument>("produtos").Indexes.ListAsync()).ToListAsync();
            productIndexes.Select(i => i["name"].AsString).Should().Contain("Title_1_Price_-1");

            var repository = new PersonRepository(context);
            await repository.InsertAsync(new PersonTest { Name = "Único" });
            await repository.Invoking(r => r.InsertAsync(new PersonTest { Name = "Único" }))
                            .Should().ThrowAsync<MongoWriteException>();
        }

        [SkippableFact]
        public async Task EnsureMongoIndexesAsync_sem_indices_registrados_nao_faz_nada()
        {
            var services = new ServiceCollection();
            await using var provider = services.BuildServiceProvider();

            (await provider.EnsureMongoIndexesAsync()).Should().BeEmpty();
        }

        [SkippableFact]
        public async Task Telemetria_gera_spans_e_metricas_das_operacoes_e_transacoes()
        {
            var context = _fixture.CreateContext();
            var activities = new ConcurrentQueue<Activity>();
            var measurements = new ConcurrentQueue<(string Instrument, double Value, Dictionary<string, object?> Tags)>();

            using var activityListener = new ActivityListener
            {
                ShouldListenTo = source => source.Name == MarraiaMongoDbTelemetry.ActivitySourceName,
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = activities.Enqueue
            };
            ActivitySource.AddActivityListener(activityListener);

            using var meterListener = new MeterListener
            {
                InstrumentPublished = (instrument, listener) =>
                {
                    if (instrument.Meter.Name == MarraiaMongoDbTelemetry.MeterName)
                        listener.EnableMeasurementEvents(instrument);
                }
            };
            meterListener.SetMeasurementEventCallback<double>((instrument, value, tags, _) =>
                measurements.Enqueue((instrument.Name, value, ToDictionary(tags))));
            meterListener.Start();

            var repository = new PersonRepository(context);
            await repository.InsertAsync(new PersonTest { Name = "Telemetria", Surname = "OTel" });
            await repository.GetBySurnameAsync("OTel");

            await using (var uow = new MongoUnitOfWork(context))
            {
                var transactional = new PersonRepository(context, uow);
                await uow.ExecuteInTransactionAsync(ct => transactional.CountAsync(cancellationToken: ct));
            }

            var insert = activities.Should().ContainSingle(a => a.DisplayName == "PersonRepository.InsertAsync").Subject;
            insert.GetTagItem("db.system.name").Should().Be("mongodb");
            insert.GetTagItem("db.collection.name").Should().Be(nameof(PersonTest));
            insert.GetTagItem("marraia.in_transaction").Should().Be(false);

            activities.Should().ContainSingle(a => a.DisplayName == "PersonRepository.GetBySurnameAsync");

            var transaction = activities.Should().ContainSingle(a => a.DisplayName == "MongoUnitOfWork.Transaction").Subject;
            transaction.GetTagItem("marraia.transaction.outcome").Should().Be("commit");
            var count = activities.Should().ContainSingle(a => a.DisplayName == "PersonRepository.CountAsync").Subject;
            count.ParentSpanId.Should().Be(transaction.SpanId, "operações dentro do ExecuteInTransactionAsync são filhas do span da transação");
            count.GetTagItem("marraia.in_transaction").Should().Be(true);

            measurements.Should().Contain(m => m.Instrument == "marraia.mongodb.operation.duration"
                                               && Equals(m.Tags["marraia.repository.method"], "InsertAsync"));
            measurements.Should().Contain(m => m.Instrument == "marraia.mongodb.transaction.duration"
                                               && Equals(m.Tags["marraia.transaction.outcome"], "commit"));
        }

        private static Dictionary<string, object?> ToDictionary(ReadOnlySpan<KeyValuePair<string, object?>> tags)
        {
            var result = new Dictionary<string, object?>();
            foreach (var tag in tags)
                result[tag.Key] = tag.Value;
            return result;
        }
    }
}
