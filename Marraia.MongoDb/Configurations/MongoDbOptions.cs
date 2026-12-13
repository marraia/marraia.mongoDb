using System;
using Microsoft.Extensions.Configuration;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Marraia.MongoDb.Configurations
{
    /// <summary>Configuração da conexão com o MongoDb.</summary>
    public class MongoDbOptions
    {
        /// <summary>Seção lida do appsettings por <c>AddMongoDb()</c>: <c>MongoSettings:Connection</c> e <c>MongoSettings:Database</c>.</summary>
        public const string DefaultSectionName = "MongoSettings";

        /// <summary>Connection string do MongoDb (ex.: <c>mongodb://localhost:27017</c>).</summary>
        public string? ConnectionString { get; set; }

        /// <summary>Nome do database.</summary>
        public string? Database { get; set; }

        /// <summary>
        /// Representação do Guid gravado no MongoDb. Padrão: <see cref="GuidRepresentation.CSharpLegacy"/>,
        /// a mesma das versões anteriores desta biblioteca, para continuar lendo os dados já gravados.
        /// Em um banco novo, prefira <see cref="GuidRepresentation.Standard"/> (padrão de outros drivers e linguagens).
        /// </summary>
        /// <remarks>
        /// Trocar a representação num banco que já tem dados faz os Guids gravados antes não serem mais encontrados.
        /// O registro é global (vale para o processo inteiro) e o primeiro registro vence: se a aplicação já tiver
        /// registrado um serializer de Guid, ele é mantido.
        /// </remarks>
        public GuidRepresentation GuidRepresentation { get; set; } = GuidRepresentation.CSharpLegacy;

        /// <summary>
        /// Registra o serializer de Guid com <see cref="GuidRepresentation"/>. Padrão: true.
        /// Use false se a aplicação já registra o próprio serializer de Guid.
        /// </summary>
        public bool RegisterGuidSerializer { get; set; } = true;

        /// <summary>
        /// Ajustes extras no <see cref="MongoClientSettings"/> criado a partir da connection string
        /// (timeouts, pool, read preference, credenciais, telemetria do driver etc.).
        /// </summary>
        public Action<MongoClientSettings>? ConfigureClientSettings { get; set; }

        /// <summary>Lê <c>Connection</c> e <c>Database</c> da seção <paramref name="sectionName"/>, se existirem.</summary>
        public MongoDbOptions ReadFrom(IConfiguration configuration, string sectionName = DefaultSectionName)
        {
            if (configuration is null)
                throw new ArgumentNullException(nameof(configuration));

            ConnectionString = configuration[$"{sectionName}:Connection"] ?? ConnectionString;
            Database = configuration[$"{sectionName}:Database"] ?? Database;
            return this;
        }
    }
}
