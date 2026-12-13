using System;
using Marraia.MongoDb.Core;
using Marraia.MongoDb.Repositories.Interfaces;

namespace Marraia.MongoDb.Repositories
{
    /// <summary>Nome antigo de <see cref="RepositoryBase{TEntity, TKey}"/>, mantido para facilitar a migração.</summary>
    [Obsolete("Use RepositoryBase<TEntity, TKey>. MongoDbRepositoryBase será removida na versão 3.0.")]
    public abstract class MongoDbRepositoryBase<TEntity, TKey> : RepositoryBase<TEntity, TKey>
        where TEntity : Entity<TKey>
    {
        protected MongoDbRepositoryBase(IMongoContext context)
            : base(context)
        {
        }
    }

    /// <summary>Nome antigo de <see cref="RepositoryStandard{TEntity, TKey}"/>, mantido para facilitar a migração.</summary>
    [Obsolete("Use RepositoryStandard<TEntity, TKey>. MongoDbRepositoryStandard será removida na versão 3.0.")]
    public abstract class MongoDbRepositoryStandard<TEntity, TKey> : RepositoryStandard<TEntity, TKey>
        where TEntity : Entity<TKey>
    {
        protected MongoDbRepositoryStandard(IMongoContext context)
            : base(context)
        {
        }
    }
}
