# Marraia.MongoDb

[![NuGet](https://img.shields.io/nuget/v/Marraia.MongoDb.svg)](https://www.nuget.org/packages/Marraia.MongoDb)
[![Downloads](https://img.shields.io/nuget/dt/Marraia.MongoDb.svg)](https://www.nuget.org/packages/Marraia.MongoDb)
[![CI](https://github.com/marraia/marraia.mongoDb/actions/workflows/dotnet.yml/badge.svg)](https://github.com/marraia/marraia.mongoDb/actions/workflows/dotnet.yml)

Repositórios prontos para o MongoDb em aplicações .NET: CRUD, consultas por filtro, paginação e contagem, transações com Unit of Work, criação de índices e telemetria OpenTelemetry, com `CancellationToken` em todas as operações.

Pacote **.NET Standard 2.1**: funciona em .NET Core 3.x e .NET 5 a 10 (testado em .NET 10). Usa o MongoDB.Driver 3.x.

```
dotnet add package Marraia.MongoDb
```

## 1. Configuração

Adicione a conexão no **appsettings.json**:

```json
"MongoSettings": {
  "Connection": "mongodb://localhost:27017/",
  "Database": "MeuBanco"
}
```

E registre no **Program.cs**:

```csharp
using Marraia.MongoDb.Configurations;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddMongoDb();
```

### Outras formas de configurar

```csharp
// Connection string e database informados no código (não lê o appsettings)
builder.Services.AddMongoDb("mongodb://localhost:27017", "MeuBanco");

// Lê o appsettings e ajusta o que for preciso
builder.Services.AddMongoDb(options =>
{
    options.Database = "OutroBanco";
    options.ConfigureClientSettings = settings =>
    {
        settings.ServerSelectionTimeout = TimeSpan.FromSeconds(5);
        settings.MaxConnectionPoolSize = 200;
    };
});
```

| Opção | Padrão | Descrição |
|---|---|---|
| `ConnectionString` | `MongoSettings:Connection` | Connection string do MongoDb. |
| `Database` | `MongoSettings:Database` | Nome do database. |
| `GuidRepresentation` | `CSharpLegacy` | Formato do Guid gravado. Veja [Guid](#guid). |
| `RegisterGuidSerializer` | `true` | Use `false` se a aplicação já registra o próprio serializer de Guid. |
| `ConfigureClientSettings` | — | Ajustes no `MongoClientSettings` (timeouts, pool, read preference etc.). |

O `AddMongoDb` registra o `IMongoContext` como **Singleton** (o `MongoClient` deve ser único na aplicação) e a `IMongoUnitOfWork` como **Scoped** (veja [Transações](#4-transações)).

## 2. Entidade

Herde de **`Entity<TKey>`**, onde `TKey` é o tipo do Id (`_id` no MongoDb): `Guid`, `ObjectId`, `string`, `int`, `long` etc.

```csharp
using Marraia.MongoDb.Attributes;
using Marraia.MongoDb.Core;

[CollectionName("pessoas")] // opcional: sem o atributo, a collection tem o nome da classe ("Person")
public class Person : Entity<Guid>
{
    public Person(string name, string surname)
    {
        Name = name;
        Surname = surname;
    }

    public string Name { get; private set; }
    public string Surname { get; private set; }
}
```

**Geração do Id no Insert:** com o Id vazio, `Guid` e `ObjectId` são gerados pelo driver, e `string` (null ou vazio) recebe um ObjectId em texto. Outros tipos (ex.: `int`) precisam do Id atribuído antes de inserir.

**Igualdade:** duas entidades são iguais quando são do mesmo tipo e têm o mesmo Id. Entidades novas (Id ainda vazio) só são iguais a elas mesmas.

## 3. Repositório

Herde de **`RepositoryBase<TEntity, TKey>`**:

```csharp
using Marraia.MongoDb.Repositories;
using Marraia.MongoDb.Repositories.Interfaces;

public interface IPersonRepository : IRepositoryBase<Person, Guid> { }

public class PersonRepository : RepositoryBase<Person, Guid>, IPersonRepository
{
    public PersonRepository(IMongoContext context) : base(context) { }
}
```

```csharp
builder.Services.AddScoped<IPersonRepository, PersonRepository>();
```

Métodos disponíveis (todos aceitam `CancellationToken`):

| Método | Retorno | Descrição |
|---|---|---|
| `InsertAsync(entity)` | `Task` | Insere. |
| `InsertManyAsync(entities)` | `Task` | Insere vários numa única operação (lista vazia não faz nada). |
| `UpdateAsync(entity)` | `Task<bool>` | Substitui pelo Id. `false` se o Id não existir. |
| `UpsertAsync(entity)` | `Task` | Substitui pelo Id ou insere, se não existir. |
| `DeleteAsync(id)` | `Task<bool>` | Exclui pelo Id. `false` se o Id não existir. |
| `GetByIdAsync(id)` | `Task<TEntity?>` | Busca pelo Id (`null` se não existir). |
| `GetAllAsync()` | `Task<IReadOnlyList<TEntity>>` | Todos os documentos. Em collections grandes, prefira `GetPagedAsync`. |
| `FindAsync(filtro)` | `Task<IReadOnlyList<TEntity>>` | Documentos que atendem ao filtro. |
| `GetPagedAsync(page, pageSize, filtro?, orderBy?, descending?)` | `Task<PagedResult<TEntity>>` | Uma página (começa em 1) e o total. Sem `orderBy`, ordena pelo Id. |
| `CountAsync(filtro?)` | `Task<long>` | Quantidade de documentos. |
| `ExistsAsync(filtro)` | `Task<bool>` | Se existe ao menos um documento. |

```csharp
var silvas = await repository.FindAsync(p => p.Surname == "Silva");

var page = await repository.GetPagedAsync(page: 2, pageSize: 20,
                                          filter: p => p.Surname == "Silva",
                                          orderBy: p => p.Name);
// page.Items, page.TotalCount, page.TotalPages, page.HasNextPage, page.HasPreviousPage

if (await repository.ExistsAsync(p => p.Name == "Ana")) { ... }
```

### Consultas próprias

A propriedade protegida **`Collection`** dá acesso direto à `IMongoCollection<TEntity>` da entidade, para usar qualquer recurso do driver:

```csharp
public class PersonRepository : RepositoryBase<Person, Guid>, IPersonRepository
{
    public PersonRepository(IMongoContext context) : base(context) { }

    // Find(...) participa da transação ativa, se houver; MeasureAsync(...) gera span e métrica como os métodos prontos
    public Task<List<Person>> GetBySurnameAsync(string surname, CancellationToken cancellationToken = default)
        => MeasureAsync(() => Find(p => p.Surname == surname)
                                .SortBy(p => p.Name)
                                .ToListAsync(cancellationToken));

    // Os métodos da base são virtuais e podem ser sobrescritos
    public override Task<Person?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => base.GetByIdAsync(id, cancellationToken);
}
```

Se o repositório só tem consultas próprias e não precisa do CRUD pronto, herde de **`RepositoryStandard<TEntity, TKey>`**, que expõe apenas a `Collection` e os auxiliares `Find`, `Session` e `MeasureAsync`.

## 4. Transações

> Transações exigem MongoDb em **replica set** ou **sharded cluster** (MongoDb Atlas já é replica set). Um servidor standalone não aceita transações.

Para que o repositório participe das transações, receba também a **`IMongoUnitOfWork`** no construtor. Repositórios sem ela continuam funcionando, só que fora das transações.

```csharp
using Marraia.MongoDb.UoW.Interfaces;

public class PersonRepository : RepositoryBase<Person, Guid>, IPersonRepository
{
    public PersonRepository(IMongoContext context, IMongoUnitOfWork unitOfWork)
        : base(context, unitOfWork) { }
}
```

A `IMongoUnitOfWork` é Scoped: no mesmo escopo (ex.: a mesma requisição HTTP), todos os repositórios usam a mesma transação.

### Forma recomendada: `ExecuteInTransactionAsync`

Inicia a transação, executa, confirma e, em caso de erro, desfaz. Se o erro for passageiro (o servidor o marca como `TransientTransactionError`, ex.: `WriteConflict` quando duas transações alteram o mesmo documento), **repete a transação inteira**.

```csharp
public class TransferService(IMongoUnitOfWork unitOfWork, IAccountRepository accounts)
{
    public Task TransferAsync(Guid from, Guid to, decimal amount, CancellationToken ct)
        => unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var source = await accounts.GetByIdAsync(from, token);
            var target = await accounts.GetByIdAsync(to, token);
            source!.Withdraw(amount);
            target!.Deposit(amount);
            await accounts.UpdateAsync(source, token);
            await accounts.UpdateAsync(target, token);
        }, cancellationToken: ct);
}
```

> ⚠️ Como a operação pode rodar mais de uma vez, coloque nela **só acesso ao banco**: nada de enviar e-mail, publicar mensagem ou chamar outra API.

| `TransactionRetryOptions` | Padrão | Descrição |
|---|---|---|
| `MaxRetries` | `3` | Quantas vezes repetir a transação (e o commit com resultado desconhecido). `0` não repete. |
| `BaseDelay` | `100 ms` | Espera entre as tentativas (cresce a cada tentativa, com variação aleatória). |
| `TransactionOptions` | `null` | Read concern, write concern e read preference da transação. |

### Controle manual

```csharp
await unitOfWork.BeginTransactionAsync();
try
{
    await people.InsertAsync(person);
    await orders.InsertAsync(order);
    await unitOfWork.CommitAsync();
}
catch
{
    await unitOfWork.RollbackAsync();
    throw;
}
```

`CommitAsync` e `RollbackAsync` retornam `false` se não houver transação ativa. Se a `IMongoUnitOfWork` for descartada (fim do escopo) com a transação aberta, ela é desfeita.

> Uma sessão do MongoDb não aceita operações em paralelo: dentro da transação, faça as operações em sequência (sem `Task.WhenAll`).

## 5. Índices

Registre os índices junto com o MongoDb e crie-os na inicialização da aplicação:

```csharp
builder.Services.AddMongoDb();
builder.Services.AddMongoIndex<Person>(k => k.Ascending(p => p.Email),
                                       new CreateIndexOptions<Person> { Unique = true, Name = "ux_email" });
builder.Services.AddMongoIndex<Order>(k => k.Ascending(o => o.CustomerId).Descending(o => o.CreatedAt));

var app = builder.Build();
await app.Services.EnsureMongoIndexesAsync();
```

A criação é idempotente: um índice que já existe com a mesma definição não é recriado. Se o repositório usa um nome de collection diferente do padrão, informe-o no parâmetro `collectionName`.

## 6. Observabilidade (OpenTelemetry)

A biblioteca gera **traces** e **métricas** pelo `ActivitySource` e pelo `Meter` chamados `Marraia.MongoDb`. Para coletar, registre-os no OpenTelemetry:

```csharp
using Marraia.MongoDb.Diagnostics;

builder.Services.AddOpenTelemetry()
    .WithTracing(t => t.AddSource(MarraiaMongoDbTelemetry.ActivitySourceName) /* + exporter */)
    .WithMetrics(m => m.AddMeter(MarraiaMongoDbTelemetry.MeterName) /* + exporter */);
```

Sem listener registrado, a instrumentação não grava nada e o custo é desprezível.

**Spans:**
- `PersonRepository.InsertAsync` (um por operação de repositório), com as tags `db.system.name`, `db.collection.name`, `marraia.repository`, `marraia.repository.method`, `marraia.in_transaction` e, em caso de erro, `error.type` (ex.: `DuplicateKey`, `WriteConflict`).
- `MongoUnitOfWork.Transaction`, com `marraia.transaction.outcome` (`commit`, `rollback`, `retry`, `error`). No `ExecuteInTransactionAsync`, existe um span por tentativa (com `marraia.transaction.attempt`), e as operações dos repositórios ficam como filhas dele.

**Métricas:**

| Nome | Tipo | Descrição |
|---|---|---|
| `marraia.mongodb.operation.duration` | Histograma (s) | Duração de cada operação de repositório. |
| `marraia.mongodb.transaction.duration` | Histograma (s) | Duração das transações, do início ao Commit/Rollback. |
| `marraia.mongodb.transaction.retries` | Contador | Novas tentativas feitas pelo `ExecuteInTransactionAsync`. |

## Guid

Por padrão, os Guids são gravados no formato **`CSharpLegacy`**, o mesmo das versões anteriores desta biblioteca, para que os dados já gravados continuem sendo lidos.

Em um **banco novo**, prefira o formato **`Standard`** (o padrão dos outros drivers e linguagens):

```csharp
builder.Services.AddMongoDb(o => o.GuidRepresentation = GuidRepresentation.Standard);
```

> ⚠️ Não troque o formato num banco que já tem dados: os Guids gravados antes deixam de ser encontrados.
> O registro do formato é global no processo, e o primeiro registro vence.

**Qual formato o seu banco usa?** Depende da versão da Marraia.MongoDb que gravou os dados:

| Versão que gravou os dados | Formato | Configuração na 2.0 |
|---|---|---|
| 1.0.x a 1.1.2 | `CSharpLegacy` | nenhuma (é o padrão) |
| **1.1.3 a 1.1.6** | **`Standard`** | `o.GuidRepresentation = GuidRepresentation.Standard` |
| 1.1.7 | `CSharpLegacy` | nenhuma (é o padrão) |

Na dúvida, consulte um documento no banco: `_id` como `UUID("...")` (binário subtipo 4) é `Standard`; `Binary(..., 3)` / `LUUID("...")` (subtipo 3) é `CSharpLegacy`.

## Migrando da versão 1.x

| 1.x | 2.0 |
|---|---|
| `MongoDbRepositoryBase<TEntity, TKey>` | `RepositoryBase<TEntity, TKey>` (o nome antigo ainda funciona, marcado como obsoleto) |
| `MongoDbRepositoryStandard<TEntity, TKey>` | `RepositoryStandard<TEntity, TKey>` (idem) |
| `Entity<TKey> where TKey : struct` | `Entity<TKey>` aceita também `string` |
| `public Collection` | `protected Collection` (acesso só dentro do repositório) |
| `UpdateAsync` / `DeleteAsync` retornam `Task` | retornam `Task<bool>` |
| `GetAllAsync` retorna `IEnumerable<TEntity>` | retorna `IReadOnlyList<TEntity>` |
| Overrides: `InsertAsync(TEntity)` | `InsertAsync(TEntity, CancellationToken)` (todos os métodos ganharam o `CancellationToken`) |
| Duas entidades novas (Id vazio) eram iguais | só são iguais a elas mesmas; tipos diferentes com o mesmo Id não são iguais |

A configuração (`MongoSettings` no appsettings e `services.AddMongoDb()`) continua igual. Se os seus dados foram gravados pelas versões 1.1.3 a 1.1.6, veja a seção [Guid](#guid).
