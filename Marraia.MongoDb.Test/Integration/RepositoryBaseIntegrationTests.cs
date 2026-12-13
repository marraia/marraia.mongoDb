using FluentAssertions;
using Marraia.MongoDb.Configurations;
using Marraia.MongoDb.Repositories.Interfaces;
using Marraia.MongoDb.Test.Comum;
using Marraia.MongoDb.Test.Comum.Entities;
using Marraia.MongoDb.Test.Comum.Faker;
using Marraia.MongoDb.Test.Comum.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Marraia.MongoDb.Test.Integration
{
    [Collection(MongoCollection.Name)]
    public class RepositoryBaseIntegrationTests
    {
        private readonly MongoFixture _fixture;

        public RepositoryBaseIntegrationTests(MongoFixture fixture) => _fixture = fixture;

        private (IMongoContext context, PersonRepository repository) CreatePersonRepository()
        {
            var context = _fixture.CreateContext();
            return (context, new PersonRepository(context));
        }

        [SkippableFact]
        public async Task InsertAsync_e_GetByIdAsync_gravam_e_leem_a_entidade()
        {
            var (_, repository) = CreatePersonRepository();
            var person = GeneratePersonFaker.CreatePersonObjectFaker(Guid.NewGuid());

            await repository.InsertAsync(person);
            var found = await repository.GetByIdAsync(person.Id);

            found.Should().NotBeNull();
            found!.Id.Should().Be(person.Id);
            found.Name.Should().Be(person.Name);
            found.Surname.Should().Be(person.Surname);
        }

        [SkippableFact]
        public async Task GetByIdAsync_retorna_null_quando_nao_existe()
        {
            var (_, repository) = CreatePersonRepository();

            var found = await repository.GetByIdAsync(Guid.NewGuid());

            found.Should().BeNull();
        }

        [SkippableFact]
        public async Task InsertAsync_gera_o_Guid_quando_o_Id_esta_vazio()
        {
            var (_, repository) = CreatePersonRepository();
            var person = new PersonTest(Guid.Empty) { Name = "Ana", Surname = "Silva" };

            await repository.InsertAsync(person);

            person.Id.Should().NotBe(Guid.Empty);
            (await repository.GetByIdAsync(person.Id)).Should().NotBeNull();
        }

        [SkippableFact]
        public async Task UpdateAsync_retorna_true_quando_existe_e_false_quando_nao_existe()
        {
            var (_, repository) = CreatePersonRepository();
            var person = GeneratePersonFaker.CreatePersonObjectFaker(Guid.NewGuid());
            await repository.InsertAsync(person);

            person.Name = "Alterado";
            var updated = await repository.UpdateAsync(person);
            var missing = await repository.UpdateAsync(GeneratePersonFaker.CreatePersonObjectFaker(Guid.NewGuid()));

            updated.Should().BeTrue();
            missing.Should().BeFalse();
            (await repository.GetByIdAsync(person.Id))!.Name.Should().Be("Alterado");
            (await repository.CountAsync()).Should().Be(1, "UpdateAsync não deve inserir quando o Id não existe");
        }

        [SkippableFact]
        public async Task UpsertAsync_insere_e_depois_substitui()
        {
            var (_, repository) = CreatePersonRepository();
            var person = GeneratePersonFaker.CreatePersonObjectFaker(Guid.NewGuid());

            await repository.UpsertAsync(person);
            person.Surname = "Novo";
            await repository.UpsertAsync(person);

            (await repository.CountAsync()).Should().Be(1);
            (await repository.GetByIdAsync(person.Id))!.Surname.Should().Be("Novo");
        }

        [SkippableFact]
        public async Task DeleteAsync_retorna_true_quando_exclui_e_false_quando_nao_existe()
        {
            var (_, repository) = CreatePersonRepository();
            var person = GeneratePersonFaker.CreatePersonObjectFaker(Guid.NewGuid());
            await repository.InsertAsync(person);

            (await repository.DeleteAsync(person.Id)).Should().BeTrue();
            (await repository.DeleteAsync(person.Id)).Should().BeFalse();
            (await repository.GetByIdAsync(person.Id)).Should().BeNull();
        }

        [SkippableFact]
        public async Task InsertManyAsync_GetAllAsync_CountAsync_e_ExistsAsync()
        {
            var (_, repository) = CreatePersonRepository();
            var people = GeneratePersonFaker.CreateListPersonObjectFaker(10).ToList();
            people[0].Name = "Zuleica";

            await repository.InsertManyAsync(people);
            await repository.InsertManyAsync(Array.Empty<PersonTest>()); // lista vazia não faz nada

            (await repository.GetAllAsync()).Should().HaveCount(10);
            (await repository.CountAsync()).Should().Be(10);
            (await repository.CountAsync(p => p.Name == "Zuleica")).Should().BeGreaterThanOrEqualTo(1);
            (await repository.ExistsAsync(p => p.Name == "Zuleica")).Should().BeTrue();
            (await repository.ExistsAsync(p => p.Name == "Ninguém")).Should().BeFalse();
        }

        [SkippableFact]
        public async Task FindAsync_filtra_pela_expressao()
        {
            var (_, repository) = CreatePersonRepository();
            await repository.InsertManyAsync(new[]
            {
                new PersonTest { Name = "Ana", Surname = "Silva" },
                new PersonTest { Name = "Bruno", Surname = "Silva" },
                new PersonTest { Name = "Carla", Surname = "Souza" },
            });

            var silvas = await repository.FindAsync(p => p.Surname == "Silva");

            silvas.Select(p => p.Name).Should().BeEquivalentTo(new[] { "Ana", "Bruno" });
        }

        [SkippableFact]
        public async Task GetPagedAsync_pagina_ordena_e_informa_o_total()
        {
            var (_, repository) = CreatePersonRepository();
            var people = Enumerable.Range(1, 25)
                                   .Select(i => new PersonTest { Name = $"P{i:00}", Surname = i % 2 == 0 ? "Par" : "Impar" })
                                   .ToList();
            await repository.InsertManyAsync(people);

            var page3 = await repository.GetPagedAsync(3, 10, orderBy: p => p.Name);
            var pares = await repository.GetPagedAsync(1, 5, p => p.Surname == "Par", p => p.Name, descending: true);
            var byId = await repository.GetPagedAsync(1, 25);

            page3.Items.Select(p => p.Name).Should().Equal("P21", "P22", "P23", "P24", "P25");
            page3.TotalCount.Should().Be(25);
            page3.TotalPages.Should().Be(3);
            page3.HasNextPage.Should().BeFalse();
            page3.HasPreviousPage.Should().BeTrue();

            pares.TotalCount.Should().Be(12);
            pares.Items.Select(p => p.Name).Should().Equal("P24", "P22", "P20", "P18", "P16");
            pares.HasNextPage.Should().BeTrue();

            byId.Items.Should().HaveCount(25);
        }

        [SkippableFact]
        public async Task GetPagedAsync_rejeita_pagina_e_tamanho_invalidos()
        {
            var (_, repository) = CreatePersonRepository();

            await repository.Invoking(r => r.GetPagedAsync(0, 10)).Should().ThrowAsync<ArgumentOutOfRangeException>();
            await repository.Invoking(r => r.GetPagedAsync(1, 0)).Should().ThrowAsync<ArgumentOutOfRangeException>();
        }

        [SkippableFact]
        public async Task CancellationToken_cancelado_interrompe_a_operacao()
        {
            var (_, repository) = CreatePersonRepository();
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await repository.Invoking(r => r.GetAllAsync(cts.Token)).Should().ThrowAsync<OperationCanceledException>();
        }

        [SkippableFact]
        public async Task Guid_gravado_por_versoes_anteriores_CSharpLegacy_continua_legivel()
        {
            var (context, repository) = CreatePersonRepository();
            var id = Guid.NewGuid();

            // Documento gravado como na versão 1.x (Guid em binário subtipo 3, ordem de bytes do C#).
            var raw = context.Database.GetCollection<BsonDocument>(nameof(PersonTest));
            await raw.InsertOneAsync(new BsonDocument
            {
                { "_id", new BsonBinaryData(id, GuidRepresentation.CSharpLegacy) },
                { "Name", "Legado" },
                { "Surname", "1.x" }
            });

            var found = await repository.GetByIdAsync(id);

            found.Should().NotBeNull();
            found!.Name.Should().Be("Legado");

            var person = new PersonTest { Name = "Novo", Surname = "2.x" };
            await repository.InsertAsync(person);
            var stored = await raw.Find(Builders<BsonDocument>.Filter.Eq("Name", "Novo")).SingleAsync();
            stored["_id"].AsBsonBinaryData.SubType.Should().Be(BsonBinarySubType.UuidLegacy,
                "a 2.0 continua gravando no mesmo formato por padrão");
        }

        [SkippableFact]
        public async Task Entidade_com_Id_string_gera_o_Id_e_usa_o_nome_do_atributo_CollectionName()
        {
            var context = _fixture.CreateContext();
            var repository = new ProductRepository(context);
            var product = new ProductTest("Caneta", 2.5);

            await repository.InsertAsync(product);
            await repository.InsertAsync(new ProductTest("SKU-1", "Caderno", 15));

            repository.ResolvedCollectionName.Should().Be("produtos");
            product.Id.Should().NotBeNullOrEmpty();
            ObjectId.TryParse(product.Id, out _).Should().BeTrue();
            (await repository.GetByIdAsync(product.Id))!.Title.Should().Be("Caneta");
            (await repository.GetByIdAsync("SKU-1"))!.Title.Should().Be("Caderno");

            var raw = await context.Database.GetCollection<BsonDocument>("produtos")
                                   .Find(Builders<BsonDocument>.Filter.Eq("Title", "Caneta")).SingleAsync();
            raw["_id"].BsonType.Should().Be(BsonType.String);
        }

        [SkippableFact]
        public async Task RepositoryStandard_permite_consultas_proprias_pela_Collection()
        {
            var context = _fixture.CreateContext();
            await new ProductRepository(context).InsertManyAsync(new[]
            {
                new ProductTest("A", 30), new ProductTest("B", 5), new ProductTest("C", 10)
            });

            var cheaper = await new ProductQueryRepository(context).GetCheaperThanAsync(20);

            cheaper.Select(p => p.Title).Should().Equal("B", "C");
        }

        [SkippableFact]
        public async Task Nome_antigo_MongoDbRepositoryBase_continua_funcionando_com_Id_ObjectId()
        {
            var repository = new OrderLegacyRepository(_fixture.CreateContext());
            var order = new OrderTest { Customer = "Maria" };

            await repository.InsertAsync(order);

            order.Id.Should().NotBe(ObjectId.Empty);
            (await repository.GetByIdAsync(order.Id))!.Customer.Should().Be("Maria");
        }

        [SkippableFact]
        public async Task AddMongoDb_le_o_appsettings_e_o_configure_pode_sobrescrever()
        {
            Skip.If(_fixture.ConnectionString is null, _fixture.UnavailableReason);
            var database = MongoFixture.NewDatabaseName();
            var timeoutConfigured = false;

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["MongoSettings:Connection"] = _fixture.ConnectionString,
                    ["MongoSettings:Database"] = "sera_sobrescrito"
                })
                .Build();

            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(configuration);
            services.AddMongoDb(o =>
            {
                o.Database = database;
                o.ConfigureClientSettings = s =>
                {
                    s.ServerSelectionTimeout = TimeSpan.FromSeconds(5);
                    timeoutConfigured = true;
                };
            });
            services.AddScoped<IPersonRepository, PersonRepository>();

            using var provider = services.BuildServiceProvider();
            var context = provider.GetRequiredService<IMongoContext>();
            var repository = provider.GetRequiredService<IPersonRepository>();
            await repository.InsertAsync(new PersonTest { Name = "DI" });

            context.Database.DatabaseNamespace.DatabaseName.Should().Be(database);
            context.Client.Settings.ServerSelectionTimeout.Should().Be(TimeSpan.FromSeconds(5));
            timeoutConfigured.Should().BeTrue();
            (await repository.CountAsync()).Should().Be(1);
        }

        [SkippableFact]
        public async Task AddMongoDb_com_connection_string_e_database_explicitos()
        {
            Skip.If(_fixture.ConnectionString is null, _fixture.UnavailableReason);
            var database = MongoFixture.NewDatabaseName();

            var services = new ServiceCollection();
            services.AddMongoDb(_fixture.ConnectionString!, database);
            services.AddScoped<IPersonRepository, PersonRepository>();

            using var provider = services.BuildServiceProvider();
            var repository = provider.GetRequiredService<IPersonRepository>();
            await repository.InsertAsync(new PersonTest { Name = "Explicito" });

            provider.GetRequiredService<IMongoContext>().Database.DatabaseNamespace.DatabaseName.Should().Be(database);
            (await repository.ExistsAsync(p => p.Name == "Explicito")).Should().BeTrue();
        }
    }
}
