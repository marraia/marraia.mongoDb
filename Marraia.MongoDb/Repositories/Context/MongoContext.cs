using Marraia.MongoDb.Repositories.Interfaces;
using Microsoft.Extensions.Configuration;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Bson.Serialization;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Marraia.MongoDb.Repositories.Context
{
    public class MongoContext : IMongoContext
    {
        public IMongoClient Client { get; }
        public IMongoDatabase Database { get; }

        public MongoContext(IConfiguration configuration)
        {
            var connection = configuration["MongoSettings:Connection"];
            var database = configuration["MongoSettings:Database"];

            if (connection is null || database is null)
                throw new MongoClientException("Informe em seu arquivo de configuração, o servidor e database MongoDb");

            Client = new MongoClient(connection);
            Database = Client.GetDatabase(database);

            // TryRegisterSerializer: não lança exceção se a aplicação (ou outro MongoContext) já registrou um
            // serializer de Guid. CSharpLegacy mantém a leitura dos dados já gravados por versões anteriores.
            BsonSerializer.TryRegisterSerializer(new GuidSerializer(GuidRepresentation.CSharpLegacy));
        }
    }
}
