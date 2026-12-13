using System;
using Marraia.MongoDb.Configurations;
using Marraia.MongoDb.Core;
using Marraia.MongoDb.Repositories.Interfaces;
using Microsoft.Extensions.Configuration;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;

namespace Marraia.MongoDb.Repositories.Context
{
    public class MongoContext : IMongoContext
    {
        internal const string MissingSettingsMessage = "Informe em seu arquivo de configuração, o servidor e database MongoDb";

        public IMongoClient Client { get; }
        public IMongoDatabase Database { get; }

        /// <summary>Lê <c>MongoSettings:Connection</c> e <c>MongoSettings:Database</c> do <paramref name="configuration"/>.</summary>
        public MongoContext(IConfiguration configuration)
            : this(new MongoDbOptions().ReadFrom(configuration ?? throw new ArgumentNullException(nameof(configuration))))
        {
        }

        public MongoContext(MongoDbOptions options)
        {
            if (options is null)
                throw new ArgumentNullException(nameof(options));

            if (string.IsNullOrWhiteSpace(options.ConnectionString) || string.IsNullOrWhiteSpace(options.Database))
                throw new MongoClientException(MissingSettingsMessage);

            // TryRegisterSerializer: não lança exceção se a aplicação (ou outro MongoContext) já registrou um
            // serializer de Guid. O registro é global e o primeiro vence (veja MongoDbOptions.GuidRepresentation).
            if (options.RegisterGuidSerializer)
                BsonSerializer.TryRegisterSerializer(new GuidSerializer(options.GuidRepresentation));

            EntityMappings.Register();

            var settings = MongoClientSettings.FromConnectionString(options.ConnectionString);
            options.ConfigureClientSettings?.Invoke(settings);

            Client = new MongoClient(settings);
            Database = Client.GetDatabase(options.Database);
        }
    }
}
