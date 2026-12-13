# Marraia.MongoDb

Repositórios prontos para o MongoDb em aplicações .NET: CRUD, consultas por filtro, paginação e contagem, com `CancellationToken` em todas as operações.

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

O `IMongoContext` é registrado como **Singleton**: o `MongoClient` deve ser único na aplicação.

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

    public Task<List<Person>> GetBySurnameAsync(string surname, CancellationToken cancellationToken = default)
        => Collection.Find(p => p.Surname == surname)
                     .SortBy(p => p.Name)
                     .ToListAsync(cancellationToken);

    // Os métodos da base são virtuais e podem ser sobrescritos
    public override Task<Person?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => base.GetByIdAsync(id, cancellationToken);
}
```

Se o repositório só tem consultas próprias e não precisa do CRUD pronto, herde de **`RepositoryStandard<TEntity, TKey>`**, que expõe apenas a `Collection`.

## Guid

Por padrão, os Guids são gravados no formato **`CSharpLegacy`**, o mesmo das versões anteriores desta biblioteca, para que os dados já gravados continuem sendo lidos.

Em um **banco novo**, prefira o formato **`Standard`** (o padrão dos outros drivers e linguagens):

```csharp
builder.Services.AddMongoDb(o => o.GuidRepresentation = GuidRepresentation.Standard);
```

> ⚠️ Não troque o formato num banco que já tem dados: os Guids gravados antes deixam de ser encontrados.
> O registro do formato é global no processo, e o primeiro registro vence.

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

A configuração (`MongoSettings` no appsettings e `services.AddMongoDb()`) continua igual.
