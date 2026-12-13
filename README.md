# Utilização do MongoDb em aplicações .NET

Adapter para conexão com o MongoDb.

Compatível com **.NET 10** e **.NET Standard 2.1** (MongoDB.Driver 3.x).


## Arquivo de configuração - String de conexão

Primeiro passo é adicionar a string de conexão com o mongodb em seu arquivo de configuração **appsettings.json**

```
"MongoSettings": {
    "Connection": "mongodb://localhost:27017/",
    "Database": "TesteMarraia"
  }
```


## Injetar o uso do MongoDb em sua aplicação

No **Program.cs** de sua aplicação, registre o MongoDb no container de injeção de dependência:
```csharp
using Marraia.MongoDb.Configurations;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddMongoDb();
```
## Herança na classe de domínio

Nas classes de domínio que serão collections no MongoDb, realizar a herança da classe **Entity < PrimaryKey >** 
Onde **PrimaryKey**, é o tipo de dado que será a identificação do objeto no MongoDb.

```
public class Person : Entity<Guid>
    {
        public Person(string name, string surname)
        {
            Id = Guid.NewGuid();
            Name = name;
            Surname = surname;
        }


        public string Name { get; private set; }
        public string Surname { get; private set; }
    }
```  

## Herança de Repositório Base
Em seu repositório use a herança da classe **MongoDbRepositoryBase<ClassDomain, PrimaryKey>**.
Onde **ClassDomain** informe sua classe de domínio
Onde **PrimaryKey** informe o tipo da identificação do objeto no MongoDb

````
public class PersonRepository : MongoDbRepositoryBase<Person, Guid>, IPersonRepository
{
   public PersonRepository(IMongoContext context) 
     : base (context)
   {
           
   }
}
````

Com essa herança, você terá os métodos:
- InsertAsync(ClassDomain)
- UpdateAsync(ClassDomain)
- DeleteAsync(PrimaryKey)
- GetByIdAsync(PrimaryKey)
- GetAllAsync()

## Sobrescrita dos métodos base

Caso necessite você poderá fazer a sobrescrita dos métodos da classe base **MongoDbRepositoryBase<ClassDomain, PrimaryKey>**
```
public class PersonRepository : MongoDbRepositoryBase<Person, Guid>, IPersonRepository
{
	public PersonRepository(IMongoContext context) 
		: base (context)
	{
		
	}

	public override async Task InsertAsync(Person entity)
	{
		await Collection
				.InsertOneAsync(entity);
	}

	public override async Task<Person> GetByIdAsync(Guid id)
	{
		return await Collection
					   .AsQueryable()
					   .Where(a => a.Id == id)
					   .FirstOrDefaultAsync();
	}
}
```
Perceba, que para obter o contexto da conexão com o MongoDb, existe a propriedade **Collection**, que já está injetada com a sua classe de domínio.
