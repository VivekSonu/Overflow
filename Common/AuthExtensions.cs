using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Text;

namespace Common
{
    public static class AuthExtensions
    {
        public static IServiceCollection AddKeyCloakAuthentication(this IServiceCollection services)
        {
            services.AddAuthentication()
                .AddKeycloakJwtBearer(serviceName: "keycloak", realm: "overflow", options =>
                {
                    options.RequireHttpsMetadata = false;
                    options.Audience = "overflow";
                    options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
                    {
                        ValidIssuers=
                        [
                            "http://localhost:6001/realms/overflow",
                            "http://keycloak/realms/overflow",
                            "http://id.overflow.local/realms/overflow"
                        ]
                    };
                });

            return services;
        }
    }
}
