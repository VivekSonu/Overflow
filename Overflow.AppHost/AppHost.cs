#pragma warning disable ASPIRECERTIFICATES001 // Ignore certificate warnings for development purposes

using Aspire.Hosting;
using Aspire.Hosting.Docker.Resources.ComposeNodes;
using Google.Protobuf.Collections;
using Google.Protobuf.WellKnownTypes;
using k8s.KubeConfigModels;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using System.Reflection.PortableExecutable;
using static System.Net.Mime.MediaTypeNames;

var builder = DistributedApplication.CreateBuilder(args);

//builder.AddProject<Projects.Overflow>("overflow");

var compose = builder.AddDockerComposeEnvironment("production")
    .WithDashboard(dashboard => dashboard.WithHostPort(8080));

var keycloak = builder.AddKeycloak("keycloak", 6001)
    .WithoutHttpsCertificate()
    .WithDataVolume("keycloak-data")
    .WithRealmImport("../infra/realms")
    .WithEnvironment("KC_HTTP_ENABLED", "true")
    .WithEnvironment("KC_HOSTNAME_STRICT", "false")
    //.WithEndpoint(6001,8080,"keycloak",isExternal: true)
    .WithEnvironment("VIRTUAL_HOST", "id.overflow.local")
    .WithEnvironment("VIRTUAL_PORT", "8080");

var postgres = builder.AddPostgres("postgres", port:5432)
    .WithDataVolume("postgres-data")
    .WithPgAdmin();

var typesenseApiKey = builder.AddParameter("typesense-api-key", secret: true);


    //.WithArgs("--data-dir", "/data", "--api-key", typesenseApiKey, "--enable-cors")
var typesense = builder.AddContainer("typesense", "typesense/typesense", "29.0")
    .WithVolume("typesense-data", "/data")
    .WithEnvironment("TYPESENSE_DATA_DIR","/data")
    .WithEnvironment("TYPESENSE_ENABLE_CORS","true")
    .WithEnvironment("TYPESENSE_API_KEY",typesenseApiKey)
    .WithHttpEndpoint(8108, 8108, name: "typesense");

var typesenseContainer = typesense.GetEndpoint("typesense");

var questionDb = postgres.AddDatabase("questionDb");

var rabbitmq = builder.AddRabbitMQ("messaging")
    .WithDataVolume("rabbitmq-data")
    .WithManagementPlugin(port: 15672);

var questionService = builder.AddProject<Projects.QuestionService>("question-svc")
    .WithReference(keycloak)
    .WithReference(questionDb)
    .WithReference(rabbitmq)
    .WaitFor(keycloak)
    .WaitFor(questionDb)
    .WaitFor(rabbitmq);

var searchService = builder.AddProject<Projects.SearchService>("search-svc")
    .WithEnvironment("typesense-api-key",typesenseApiKey)
    .WithReference(typesenseContainer)
    .WithReference(rabbitmq)
    .WaitFor(typesense)
    .WaitFor(rabbitmq);

var yarp = builder.AddYarp("gateway")
    .WithConfiguration(yarpBuilder =>
    {
        yarpBuilder.AddRoute("/questions/{**catch-all}", questionService);
        yarpBuilder.AddRoute("/tags/{**catch-all}", questionService);
        yarpBuilder.AddRoute("/search/{**catch-all}", searchService);
    })
    .WithEnvironment("ASPNETCORE_URLS", "http://*:8001")
    .WithEndpoint(port: 8001, targetPort: 8001, scheme: "http", name: "gateway", isExternal: true)
    .WithEnvironment("VIRTUAL_HOST","api.overflow.local")
    .WithEnvironment("VIRTUAL_PORT","8001");


if (!builder.Environment.IsDevelopment()) {    
    builder.AddContainer("nginx-proxy", "nginxproxy/nginx-proxy", "1.8")
          .WithEndpoint(8085, 80, "nginx", isExternal: true)
          .WithBindMount("/var/run/docker.sock", "/tmp/docker.sock", true);
}

//Mental model
//ThingWho               uses                              itPurpose
//.WithEnvironment(...)  Kestrel(inside your app)          “Where should I LISTEN?”
//.WithEndpoint(...)     Aspire / Docker / Hosting layer   “What should I EXPOSE?”

//Think in 2 layers (VERY IMPORTANT)
//🌐 Outside world(browser, Postman)
//        ↓
//🔌 Host port(WithEndpoint)
//        ↓
//📦 Container
//        ↓
//🚪 App listening (WithEnvironment / Kestrel)
//        ↓
//🧠 YARP routing


//var yarp = builder.AddYarp("gateway")

//    .WithConfiguration(yarpBuilder =>

//    {

//        yarpBuilder.AddRoute("/questions/{**catch-all}", questionService);

//        yarpBuilder.AddRoute("/tags/{**catch-all}", questionService);

//        yarpBuilder.AddRoute("/search/{**catch-all}", searchService);

//    })

//    .WithHostPort(8001);

builder.Build().Run();





//✅ ✅ 1.Does Aspire create separate containers?

//“when you configure any service in app.host, does it create separate container?”

//👉 ✅ YES (in most cases)
//When you do:
//builder.AddProject("gateway");
//builder.AddProject("questionService");
//builder.AddProject("searchService");

//👉 Aspire treats each as an independent service
//➡️ In container mode → each becomes its own container

//✅ ✅ 2. Does each container need .NET runtime / Kestrel?
//👉 ✅ YES — implicitly
//Each container runs your ASP.NET app, so inside it:

//✅ .NET runtime exists
//✅ Your app runs
//✅ Kestrel web server runs

//👉 You don’t manually install Kestrel — it comes with ASP.NET Core

//Think:
//Container = Mini machine
//   └── .NET runtime
//   └── Your API
//   └── Kestrel (web server)


//✅ ✅ 3. Every container runs on a port?
//👉 ✅ YES — internally
//Each container has its own port:
//ServiceInternal port
//gateway         8001
//questionService 5000/whatever
//searchService   5000/whatever

//👉 But important:

//These are internal ports
//Only exposed if you use .WithEndpoint()


//✅ ✅ 4. Where does Kestrel live?

//“will kestrel be considered inside gateway/yarp service?”

//👉 ✅ YES — inside EVERY service
//So:

//ContainerHas Kestrel?
//Gateway(YARP)      ✅ Yes
//Question Service   ✅ Yes
//Search Service     ✅ Yes

//🔥 Important insight
//👉 YARP is NOT the server
//👉 Kestrel is the actual web server
//👉 YARP runs inside Kestrel

//✅ Architecture inside Gateway container
//📦 Gateway Container
//   ├── Kestrel (listens on 8001)
//   └── YARP (routes requests)


//✅ Architecture inside QuestionService
//📦 QuestionService Container
//   ├── Kestrel (listens on some port)
//   └── Your API controllers


//✅ ✅ 5. Full request flow (THIS IS WHAT YOU NEED TO MASTER)
//Let’s trace one request:

//👇 Step 1: Browser
//http://localhost:8001/questions


//👇 Step 2: Hits host port
//.WithEndpoint(8001)

//👉 Reaches Gateway container

//👇 Step 3: Inside Gateway
//Kestrel receives request:
//http://*:8001


//👇 Step 4: YARP runs
//Sees:
/// questions

//Routes to:
//questionService


//👇 Step 5: Gateway → QuestionService
//YARP sends request like:
//http://questionService:<internal-port>/questions

//👉 Uses container network (no public exposure needed)

//👇 Step 6: Inside QuestionService

//Kestrel receives it ✅
//Controller handles it ✅


//👇 Step 7: Response goes back
//QuestionService → Gateway → Browser


//✅ ✅ 6. Your confusion — final correction
//You were thinking:

//“Port = endpoint = Kestrel = YARP confusion”

//👉 Correct model:

//🔹 Layer 1: Infrastructure

//Containers
//Ports(Endpoint)
//Networking


//🔹 Layer 2: Application

//Kestrel → receives HTTP
//YARP → routes HTTP

//What does “outside” mean?

//outside of docker? outside of machine?

//👉 ✅ “Outside” means anything NOT inside the container network
//So it includes:
//✅ Outside =

//Your browser(localhost)
//Postman
//Your host machine
//Another machine on network

//👉 Basically:
//NOT inside Docker network = outside


//✅ 2. Internal vs External clearly
//📦 Docker Network (internal world)
//   -gateway
//   - questionService
//   - searchService

//🌐 Outside world
//   -browser
//   - your laptop
//   - postman

//👉 .WithEndpoint() connects these two worlds

//✅ 3. Does container have one port or many?

//"service inside container won’t have separate port?"

//👉 ✅ Each service (ASP.NET app) listens on a port via Kestrel
//In microservices:
//✅ 1 container = 1 service = 1 main port
//Example:
//Gateway container → port 8001
//QuestionService container → port 5000

//👉 So yes:

//✅ container port == service port (in your case)


//✅ 4. What does .WithEndpoint(port, targetPort) really do?
//This is very important 👇


//.WithEndpoint(
//    port: 8001,
//    targetPort: 8001
//)

//✅ Meaning

//Term       Meaning
//target     PortPort INSIDE container
//port       Port on YOUR machine (host)

//✅ Flow
//Browser → localhost:8001
//        ↓
//Host port(port: 8001)
//        ↓
//Redirects to container → targetPort: 8001
//        ↓
//Kestrel inside container


//✅ So your statement:

//“port is virtual?”

//👉 ✅ YES(good thinking)

//port = exposed /virtual entry point
//targetPort = real port inside container


//✅ Simple analogy

//Concept     Real world
//port        Apartment building entrance
//targetPort  Actual room number
//container   Building
//👉 You enter building → go to room

//✅ 5. How does the app actually start listening?

//"how we define on which port it will run?"

//👉 ✅ THIS is .WithEnvironment(...)
//C#.WithEnvironment("ASPNETCORE_URLS", "http://*:8001")Show more lines
//👉 This tells Kestrel:

//“Listen on port 8001”


//✅ 🔥 Full mapping (VERY IMPORTANT)
//Layer       Config              Responsibility
//App level  .WithEnvironment()   Kestrel listens
//Infra level.WithEndpoint()      Port exposed to outside

//✅ 6. Connecting all together (final flow)
//Let’s trace exact request:

//✅ Step 1: Browser
//http://localhost:8001/questions


//✅ Step 2: Port mapping
//port: 8001 → targetPort: 8001

//👉 request enters container

//✅ Step 3: Inside container
//ASPNETCORE_URLS = http://*:8001

//👉 Kestrel is listening ✅

//✅ Step 4: YARP
/// questions → questionService


//✅ Step 5: Internal call
//http://questionService:<internal-port>

//(no endpoint needed)

//✅ 7. Final corrections to your thinking
//✅ Correct things you said
//✔ “port is virtual” → ✅ Yes
//✔ “internal port is real” → ✅ Yes
//✔ “container hosts service” → ✅ Yes

//❌ Slight corrections
//❌ “container port is separate from service port”
//👉 ✅ In your case:

//They are SAME (Kestrel port = container’s active port)


//✅ Final simple mental model
//.WithEnvironment → where app LISTENS
//.WithEndpoint → how outside world CONNECTS


//✅ One-line killer answer (interview)

//.WithEnvironment configures the internal listening port of the application(Kestrel), while .WithEndpoint maps a host port to that internal container port, allowing external clients to access the service.
