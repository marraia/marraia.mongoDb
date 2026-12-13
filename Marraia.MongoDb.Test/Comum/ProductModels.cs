using Marraia.MongoDb.Attributes;
using Marraia.MongoDb.Core;
using Marraia.MongoDb.Repositories;
using Marraia.MongoDb.Repositories.Interfaces;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Marraia.MongoDb.Test.Comum
{
    /// <summary>Entidade com Id string (gerado pela biblioteca quando vazio) e nome de collection pelo atributo.</summary>
    [CollectionName("produtos")]
    public class ProductTest : Entity<string>
    {
        public ProductTest(string title, double price)
        {
            Title = title;
            Price = price;
        }

        public ProductTest(string id, string title, double price) : this(title, price)
        {
            Id = id;
        }

        public string Title { get; set; }
        public double Price { get; set; }
    }

    public class ProductRepository : RepositoryBase<ProductTest, string>
    {
        public ProductRepository(IMongoContext context) : base(context) { }

        public string ResolvedCollectionName => Collection.CollectionNamespace.CollectionName;
    }

    /// <summary>Repositório só com consultas próprias, usando a Collection exposta pela RepositoryStandard.</summary>
    public class ProductQueryRepository : RepositoryStandard<ProductTest, string>
    {
        public ProductQueryRepository(IMongoContext context) : base(context) { }

        public Task<List<ProductTest>> GetCheaperThanAsync(double price)
            => Collection.Find(p => p.Price < price).SortBy(p => p.Price).ToListAsync();
    }

    /// <summary>Entidade com Id ObjectId.</summary>
    public class OrderTest : Entity<ObjectId>
    {
        public string Customer { get; set; } = string.Empty;
    }

#pragma warning disable CS0618 // Nome antigo, mantido para compatibilidade
    public class OrderLegacyRepository : MongoDbRepositoryBase<OrderTest, ObjectId>
    {
        public OrderLegacyRepository(IMongoContext context) : base(context) { }
    }
#pragma warning restore CS0618
}
