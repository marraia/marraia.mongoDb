using Marraia.MongoDb.Repositories;
using Marraia.MongoDb.Repositories.Interfaces;
using Marraia.MongoDb.Test.Comum.Entities;
using Marraia.MongoDb.Test.Comum.Interfaces;
using System;
using Marraia.MongoDb.UoW.Interfaces;
using MongoDB.Driver;

namespace Marraia.MongoDb.Test.Comum
{
    public class PersonRepository : RepositoryBase<PersonTest, Guid>, IPersonRepository
    {
        public PersonRepository(IMongoContext context)
            : base(context)
        {
        }

        /// <summary>Construtor usado pela injeção de dependência: participa das transações da UnitOfWork.</summary>
        public PersonRepository(IMongoContext context, IMongoUnitOfWork unitOfWork)
            : base(context, unitOfWork)
        {
        }

        /// <summary>Consulta própria com telemetria e participação na transação.</summary>
        public Task<List<PersonTest>> GetBySurnameAsync(string surname)
            => MeasureAsync(() => Find(p => p.Surname == surname).ToListAsync());
    }
}
