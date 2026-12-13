using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.IdGenerators;

namespace Marraia.MongoDb.Core
{
    /// <summary>Mapeamentos BSON das entidades, registrados uma vez por processo.</summary>
    internal static class EntityMappings
    {
        private static readonly object Sync = new object();
        private static bool _registered;

        public static void Register()
        {
            lock (Sync)
            {
                if (_registered)
                    return;

                // Id string vazio/null: o driver gera um ObjectId em texto no Insert (o valor continua gravado como string).
                // Guid e ObjectId já têm gerador padrão no driver. Se a aplicação já mapeou Entity<string>, o mapa dela vale.
                BsonClassMap.TryRegisterClassMap<Entity<string>>(cm =>
                {
                    cm.AutoMap();
                    cm.IdMemberMap?.SetIdGenerator(StringObjectIdGenerator.Instance);
                });

                _registered = true;
            }
        }
    }
}
