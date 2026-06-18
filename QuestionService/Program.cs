using Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Polly;
using QuestionService.Data;
using QuestionService.Services;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;
using System.Net.Sockets;
using System.Threading.Tasks;
using Wolverine;
using Wolverine.RabbitMQ;

namespace QuestionService
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.

            builder.Services.AddControllers();
            // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
            builder.Services.AddOpenApi();
            //For aspire puposes
            builder.AddServiceDefaults();

            builder.Services.AddMemoryCache();
            builder.Services.AddScoped<TagService>();

            builder.Services.AddKeyCloakAuthentication();
            //builder.Services.AddAuthentication()
            //    .AddKeycloakJwtBearer(serviceName: "keycloak", realm: "overflow", options => 
            //    {
            //        options.RequireHttpsMetadata = false;
            //        options.Audience = "overflow";
                  
            //    });

            builder.AddNpgsqlDbContext<QuestionDbContext>("questionDb");

            builder.Services.AddOpenTelemetry().WithTracing(traceProviderBuilder =>
            {
                traceProviderBuilder.SetResourceBuilder(ResourceBuilder.CreateDefault()
                    .AddService(builder.Environment.ApplicationName))
                .AddSource("Wolverine");
            });

            //var retryPolicy = Policy
            //    .Handle<BrokerUnreachableException>()
            //    .Or<SocketException>()
            //    .WaitAndRetryAsync(
            //     retryCount: 5,
            //     retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)),
            //     (exception, timeSpan, retryCount) =>
            //     {
            //         Console.WriteLine($"Retry attempt {retryCount} failed. Retrying in " +
            //                            $"{timeSpan.Seconds} seconds.");
            //     }
            //    );

            //await retryPolicy.ExecuteAsync(async () =>
            //{
            //    var endpoint=builder.Configuration.GetConnectionString("messaging")
            //    ??throw new InvalidOperationException("messaging connection string not found");

            //    var factory = new ConnectionFactory
            //    {
            //        Uri = new Uri(endpoint)
            //    };
            //    await using var connection=await factory.CreateConnectionAsync();
            //});

            await builder.UseWolverineWithRabbitMqAsync(opts =>
            {
                opts.PublishAllMessages().ToRabbitExchange("questions");
                opts.ApplicationAssembly = typeof(Program).Assembly;
            });

            //builder.Host.UseWolverine(opts =>
            //{
            //    opts.UseRabbitMqUsingNamedConnection("messaging").AutoProvision();
            //    opts.PublishAllMessages().ToRabbitExchange("questions");
            //});

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi();
            }

            app.UseAuthorization();


            app.MapControllers();

            //For aspire puposes
            app.MapDefaultEndpoints();

            using var scope = app.Services.CreateScope();
            var services = scope.ServiceProvider;
            try
            {
                var context=services.GetRequiredService<QuestionDbContext>();
                await context.Database.MigrateAsync();
            }
            catch (Exception ex)
            {
                var logger = services.GetRequiredService<ILogger<Program>>();
                logger.LogError(ex, "An error occurred while migrating the database.");
            }

            app.Run();
        }
    }
}
