using System;
using Marraia.MongoDb.Repositories.Context;
using Marraia.MongoDb.Repositories.Interfaces;
using Marraia.MongoDb.UoW;
using Marraia.MongoDb.UoW.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Marraia.MongoDb.Configurations
{
    public static class MongoDbConfigurationExtensions
    {
        /// <summary>
        /// Registra o <see cref="IMongoContext"/> (Singleton: o MongoClient deve ser único na aplicação)
        /// e a <see cref="IMongoUnitOfWork"/> (Scoped: uma transação por escopo/requisição).
        /// Lê <c>MongoSettings:Connection</c> e <c>MongoSettings:Database</c> do <see cref="IConfiguration"/>
        /// (se estiver registrado) e depois aplica <paramref name="configure"/>, que pode completar ou sobrescrever esses valores.
        /// </summary>
        /// <example>
        /// <code>
        /// builder.Services.AddMongoDb();
        /// builder.Services.AddMongoDb(o =&gt; o.GuidRepresentation = GuidRepresentation.Standard);
        /// </code>
        /// </example>
        public static IServiceCollection AddMongoDb(this IServiceCollection services,
                                                    Action<MongoDbOptions>? configure = null)
        {
            if (services is null)
                throw new ArgumentNullException(nameof(services));

            services.AddSingleton<IMongoContext>(sp =>
            {
                var options = new MongoDbOptions();

                var configuration = sp.GetService<IConfiguration>();
                if (configuration != null)
                    options.ReadFrom(configuration);

                configure?.Invoke(options);
                return new MongoContext(options);
            });

            services.AddScoped<IMongoUnitOfWork, MongoUnitOfWork>();
            return services;
        }

        /// <summary>
        /// Registra o <see cref="IMongoContext"/> e a <see cref="IMongoUnitOfWork"/> com a connection string
        /// e o database informados, sem ler o appsettings.
        /// </summary>
        public static IServiceCollection AddMongoDb(this IServiceCollection services,
                                                    string connectionString,
                                                    string database,
                                                    Action<MongoDbOptions>? configure = null)
        {
            if (services is null)
                throw new ArgumentNullException(nameof(services));

            services.AddSingleton<IMongoContext>(sp =>
            {
                var options = new MongoDbOptions { ConnectionString = connectionString, Database = database };
                configure?.Invoke(options);
                return new MongoContext(options);
            });

            services.AddScoped<IMongoUnitOfWork, MongoUnitOfWork>();
            return services;
        }
    }
}
