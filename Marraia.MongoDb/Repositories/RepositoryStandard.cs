using System;
using System.Linq.Expressions;
using Marraia.MongoDb.Attributes;
using Marraia.MongoDb.Core;
using Marraia.MongoDb.Repositories.Interfaces;
using MongoDB.Driver;

namespace Marraia.MongoDb.Repositories
{
    /// <summary>
    /// Base para repositórios com consultas próprias: dá acesso à <see cref="Collection"/> da entidade,
    /// sem os métodos de CRUD prontos (para eles, herde de <see cref="RepositoryBase{TEntity, TKey}"/>).
    /// </summary>
    /// <remarks>
    /// O nome da collection é o do atributo <see cref="CollectionNameAttribute"/> na entidade ou,
    /// sem ele, o nome da classe. Para outro critério, sobrescreva <see cref="CollectionName"/>.
    /// </remarks>
    public abstract class RepositoryStandard<TEntity, TKey>
        where TEntity : Entity<TKey>
    {
        private IMongoCollection<TEntity>? _collection;

        protected RepositoryStandard(IMongoContext context)
        {
            Context = context ?? throw new ArgumentNullException(nameof(context));
        }

        /// <summary>Contexto com o <see cref="IMongoClient"/> e o <see cref="IMongoDatabase"/>.</summary>
        protected IMongoContext Context { get; }

        /// <summary>Nome da collection da entidade.</summary>
        protected virtual string CollectionName => CollectionNameCache<TEntity>.Name;

        /// <summary>Collection da entidade (obtida uma vez por instância do repositório).</summary>
        protected virtual IMongoCollection<TEntity> Collection
            => _collection ??= Context.Database.GetCollection<TEntity>(CollectionName);

        /// <summary>Filtro <c>_id == id</c>.</summary>
        protected static FilterDefinition<TEntity> FilterById(TKey id)
            => Builders<TEntity>.Filter.Eq(x => x.Id, id);

        /// <summary>Converte a expressão em filtro; <c>null</c> vira o filtro vazio (todos os documentos).</summary>
        protected static FilterDefinition<TEntity> ToFilter(Expression<Func<TEntity, bool>>? filter)
            => filter is null ? Builders<TEntity>.Filter.Empty : Builders<TEntity>.Filter.Where(filter);
    }
}
