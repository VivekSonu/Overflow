using Aspire.Hosting;

var builder = DistributedApplication.CreateBuilder(args);

//builder.AddProject<Projects.Overflow>("overflow");

var keycloak = builder.AddKeycloak("keycloak", 6001).WithDataVolume("keycloak-data");

builder.Build().Run();
