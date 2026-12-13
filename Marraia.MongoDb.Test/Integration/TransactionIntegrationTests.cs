using FluentAssertions;
using Marraia.MongoDb.Configurations;
using Marraia.MongoDb.Repositories.Interfaces;
using Marraia.MongoDb.Test.Comum;
using Marraia.MongoDb.Test.Comum.Entities;
using Marraia.MongoDb.Test.Comum.Interfaces;
using Marraia.MongoDb.UoW;
using Marraia.MongoDb.UoW.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace Marraia.MongoDb.Test.Integration
{
    [Collection(MongoCollection.Name)]
    public class TransactionIntegrationTests
    {
        private readonly MongoFixture _fixture;

        public TransactionIntegrationTests(MongoFixture fixture) => _fixture = fixture;

        private static async Task<PersonTest> SeedAsync(IMongoContext context, string name)
        {
            var person = new PersonTest { Name = name, Surname = "Seed" };
            await new PersonRepository(context).InsertAsync(person);
            return person;
        }

        [SkippableFact]
        public async Task Commit_grava_e_Rollback_desfaz()
        {
            var context = _fixture.CreateContext();
            await SeedAsync(context, "cria a collection"); // em produção a collection normalmente já existe
            var outside = new PersonRepository(context); // sem UnitOfWork: não enxerga a transação

            await using (var uow = new MongoUnitOfWork(context))
            {
                var repository = new PersonRepository(context, uow);

                await uow.BeginTransactionAsync();
                await repository.InsertAsync(new PersonTest { Name = "Confirmado" });

                (await repository.ExistsAsync(p => p.Name == "Confirmado")).Should().BeTrue("dentro da transação a escrita é visível");
                (await outside.ExistsAsync(p => p.Name == "Confirmado")).Should().BeFalse("fora da transação ainda não é visível");

                (await uow.CommitAsync()).Should().BeTrue();
                uow.HasActiveTransaction.Should().BeFalse();

                await uow.BeginTransactionAsync();
                await repository.InsertAsync(new PersonTest { Name = "Desfeito" });
                (await uow.RollbackAsync()).Should().BeTrue();
            }

            (await outside.ExistsAsync(p => p.Name == "Confirmado")).Should().BeTrue();
            (await outside.ExistsAsync(p => p.Name == "Desfeito")).Should().BeFalse();
        }

        [SkippableFact]
        public async Task Commit_e_Rollback_sem_transacao_retornam_false_e_Begin_duplo_lanca()
        {
            using var uow = new MongoUnitOfWork(_fixture.CreateContext());

            uow.Commit().Should().BeFalse();
            (await uow.RollbackAsync()).Should().BeFalse();
            uow.Session.Should().BeNull();

            uow.BeginTransaction();
            uow.Invoking(u => u.BeginTransaction()).Should().Throw<InvalidOperationException>();
            uow.Rollback().Should().BeTrue();
        }

        [SkippableFact]
        public async Task Dispose_sem_commit_desfaz_a_transacao()
        {
            var context = _fixture.CreateContext();
            await SeedAsync(context, "cria a collection");

            using (var uow = new MongoUnitOfWork(context))
            {
                uow.BeginTransaction();
                await new PersonRepository(context, uow).InsertAsync(new PersonTest { Name = "Esquecido" });
            }

            (await new PersonRepository(context).ExistsAsync(p => p.Name == "Esquecido")).Should().BeFalse();
        }

        [SkippableFact]
        public async Task ExecuteInTransactionAsync_confirma_e_retorna_o_resultado()
        {
            var context = _fixture.CreateContext();
            await SeedAsync(context, "cria a collection");
            await using var uow = new MongoUnitOfWork(context);
            var repository = new PersonRepository(context, uow);

            var count = await uow.ExecuteInTransactionAsync(async ct =>
            {
                await repository.InsertAsync(new PersonTest { Name = "A" }, ct);
                await repository.InsertAsync(new PersonTest { Name = "B" }, ct);
                return await repository.CountAsync(cancellationToken: ct);
            });

            count.Should().Be(3);
            uow.HasActiveTransaction.Should().BeFalse();
            (await new PersonRepository(context).CountAsync()).Should().Be(3);
        }

        [SkippableFact]
        public async Task ExecuteInTransactionAsync_desfaz_tudo_quando_a_operacao_lanca()
        {
            var context = _fixture.CreateContext();
            await SeedAsync(context, "cria a collection");
            await using var uow = new MongoUnitOfWork(context);
            var repository = new PersonRepository(context, uow);

            Func<Task> action = () => uow.ExecuteInTransactionAsync(async ct =>
            {
                await repository.InsertAsync(new PersonTest { Name = "Parcial" }, ct);
                throw new InvalidOperationException("regra de negócio");
            });

            await action.Should().ThrowAsync<InvalidOperationException>().WithMessage("regra de negócio");
            uow.HasActiveTransaction.Should().BeFalse();
            (await new PersonRepository(context).ExistsAsync(p => p.Name == "Parcial")).Should().BeFalse();
        }

        [SkippableFact]
        public async Task ExecuteInTransactionAsync_repete_a_transacao_apos_WriteConflict()
        {
            var context = _fixture.CreateContext();
            var person = await SeedAsync(context, "Original");

            // Transação A altera o documento e fica aberta, segurando o "lock" de escrita.
            await using var uowA = new MongoUnitOfWork(context);
            var repositoryA = new PersonRepository(context, uowA);
            await uowA.BeginTransactionAsync();
            person.Name = "A";
            await repositoryA.UpdateAsync(person);

            // Transação B altera o mesmo documento: a 1ª tentativa recebe WriteConflict (TransientTransactionError).
            await using var uowB = new MongoUnitOfWork(context);
            var repositoryB = new PersonRepository(context, uowB);
            var attempts = 0;

            await uowB.ExecuteInTransactionAsync(async ct =>
            {
                attempts++;
                if (attempts == 2)
                    await uowA.CommitAsync(ct); // libera o documento antes da nova tentativa

                person.Name = "B";
                await repositoryB.UpdateAsync(person, ct);
            }, new TransactionRetryOptions { BaseDelay = TimeSpan.FromMilliseconds(10) });

            attempts.Should().Be(2);
            (await new PersonRepository(context).GetByIdAsync(person.Id))!.Name.Should().Be("B");
        }

        [SkippableFact]
        public async Task ExecuteInTransactionAsync_com_MaxRetries_zero_nao_repete()
        {
            var context = _fixture.CreateContext();
            var person = await SeedAsync(context, "Original");

            await using var uowA = new MongoUnitOfWork(context);
            await uowA.BeginTransactionAsync();
            person.Name = "A";
            await new PersonRepository(context, uowA).UpdateAsync(person);

            await using var uowB = new MongoUnitOfWork(context);
            var repositoryB = new PersonRepository(context, uowB);
            var attempts = 0;

            Func<Task> action = () => uowB.ExecuteInTransactionAsync(async ct =>
            {
                attempts++;
                await repositoryB.UpdateAsync(person, ct);
            }, new TransactionRetryOptions { MaxRetries = 0 });

            (await action.Should().ThrowAsync<MongoException>())
                .Which.HasErrorLabel("TransientTransactionError").Should().BeTrue();
            attempts.Should().Be(1);
            uowB.HasActiveTransaction.Should().BeFalse();
        }

        [SkippableFact]
        public async Task Injecao_de_dependencia_compartilha_a_UnitOfWork_no_mesmo_escopo()
        {
            Skip.If(_fixture.ConnectionString is null, _fixture.UnavailableReason);
            var database = MongoFixture.NewDatabaseName();

            var services = new ServiceCollection();
            services.AddMongoDb(_fixture.ConnectionString!, database);
            services.AddScoped<IPersonRepository, PersonRepository>();
            await using var provider = services.BuildServiceProvider();

            await SeedAsync(provider.GetRequiredService<IMongoContext>(), "cria a collection");

            await using (var scope = provider.CreateAsyncScope())
            {
                var uow = scope.ServiceProvider.GetRequiredService<IMongoUnitOfWork>();
                var repository = scope.ServiceProvider.GetRequiredService<IPersonRepository>();

                await uow.BeginTransactionAsync();
                await repository.InsertAsync(new PersonTest { Name = "Escopo" });
                await uow.RollbackAsync();

                (await repository.ExistsAsync(p => p.Name == "Escopo")).Should().BeFalse(
                    "o repositório resolvido no mesmo escopo usou a transação da UnitOfWork");
            }
        }
    }
}
