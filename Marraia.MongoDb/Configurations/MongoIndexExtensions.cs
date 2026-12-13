using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Marraia.MongoDb.Attributes;
using Marraia.MongoDb.Repositories.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace Marraia.MongoDb.Configurations
{
    /// <summary>Índice registrado por <see cref="MongoIndexExtensions.AddMongoIndex{TEntity}"/>.</summary>
    public interface IMongoIndexDefinition
    {
        /// <summary>Collection onde o índice será criado.</summary>
        string CollectionName { get; }

        /// <summary>Cria o índice (operação idempotente: um índice igual já existente não é recriado).</summary>
        Task<string> CreateAsync(IMongoDatabase database, CancellationToken cancellationToken);
    }

    internal sealed class MongoIndexDefinition<TEntity> : IMongoIndexDefinition
    {
        private readonly Func<IndexKeysDefinitionBuilder<TEntity>, IndexKeysDefinition<TEntity>> _keys;
        private readonly CreateIndexOptions<TEntity>? _options;

        public MongoIndexDefinition(Func<IndexKeysDefinitionBuilder<TEntity>, IndexKeysDefinition<TEntity>> keys,
                                    CreateIndexOptions<TEntity>? options,
                                    string? collectionName)
        {
            _keys = keys ?? throw new ArgumentNullException(nameof(keys));
            _options = options;
            CollectionName = string.IsNullOrWhiteSpace(collectionName) ? CollectionNameCache<TEntity>.Name : collectionName!;
        }

        public string CollectionName { get; }

        public Task<string> CreateAsync(IMongoDatabase database, CancellationToken cancellationToken)
        {
            var model = new CreateIndexModel<TEntity>(_keys(Builders<TEntity>.IndexKeys), _options);
            return database.GetCollection<TEntity>(CollectionName)
                           .Indexes
                           .CreateOneAsync(model, options: null, cancellationToken);
        }
    }

    public static class MongoIndexExtensions
    {
        /// <summary>
        /// Registra um índice para a collection de <typeparamref name="TEntity"/>, criado por
        /// <see cref="EnsureMongoIndexesAsync"/> na inicialização da aplicação.
        /// </summary>
        /// <param name="keys">Campos do índice (ex.: <c>k =&gt; k.Ascending(p =&gt; p.Email)</c>).</param>
        /// <param name="options">Opções do índice (ex.: <c>new() { Unique = true, Name = "ux_email" }</c>).</param>
        /// <param name="collectionName">Nome da collection, se o repositório usar um nome diferente do padrão
        /// (atributo <see cref="CollectionNameAttribute"/> ou nome da classe).</param>
        /// <example>
        /// <code>
        /// builder.Services.AddMongoIndex&lt;Person&gt;(k =&gt; k.Ascending(p =&gt; p.Email), new() { Unique = true });
        /// var app = builder.Build();
        /// await app.Services.EnsureMongoIndexesAsync();
        /// </code>
        /// </example>
        public static IServiceCollection AddMongoIndex<TEntity>(this IServiceCollection services,
                                                                Func<IndexKeysDefinitionBuilder<TEntity>, IndexKeysDefinition<TEntity>> keys,
                                                                CreateIndexOptions<TEntity>? options = null,
                                                                string? collectionName = null)
        {
            if (services is null)
                throw new ArgumentNullException(nameof(services));

            services.AddSingleton<IMongoIndexDefinition>(new MongoIndexDefinition<TEntity>(keys, options, collectionName));
            return services;
        }

        /// <summary>
        /// Cria os índices registrados com <see cref="AddMongoIndex{TEntity}"/>. Chame uma vez na inicialização
        /// (ex.: logo após <c>builder.Build()</c>). Índices que já existem com a mesma definição não são recriados;
        /// um índice com o mesmo nome e definição diferente faz o MongoDb lançar exceção.
        /// </summary>
        /// <returns>Nomes dos índices, na ordem em que foram registrados.</returns>
        public static async Task<IReadOnlyList<string>> EnsureMongoIndexesAsync(this IServiceProvider services,
                                                                                CancellationToken cancellationToken = default)
        {
            if (services is null)
                throw new ArgumentNullException(nameof(services));

            var definitions = services.GetServices<IMongoIndexDefinition>().ToList();
            if (definitions.Count == 0)
                return Array.Empty<string>();

            var database = services.GetRequiredService<IMongoContext>().Database;
            var names = new List<string>(definitions.Count);

            foreach (var definition in definitions)
                names.Add(await definition.CreateAsync(database, cancellationToken).ConfigureAwait(false));

            return names;
        }
    }
}
