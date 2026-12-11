using ProgLab.Server.Grading;
using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ProgLab.Runner;
using ProgLab.Runner.Compilation;
using ProgLab.Runner.Complexity;
using ProgLab.Runner.Execution;
using ProgLab.Runner.Sandbox;
using ProgLab.Runner.Testing;
using ProgLab.Server.Background;
using ProgLab.Server.CodeRuns;
using ProgLab.Server.Data;
using ProgLab.Server.Data.Seed;
using ProgLab.Server.Errors;
using ProgLab.Server.Hubs;
using ProgLab.Server.Logging;
using ProgLab.Server.Security;
using ProgLab.Server.Services;
using ProgLab.Shared;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Gizli ayarlar (bağlantı dizesi, geçici parola, JWT anahtarı) bu dosyada durur ve Git'e girmez.
// Testler kendi ayarlarını verir; gerçek veritabanına yanlışlıkla bağlanmamaları için bu dosyayı okumazlar.
if (!builder.Environment.IsEnvironment("Testing"))
{
    builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true);
    JwtKeyStore.EnsureSigningKey(builder.Configuration, Path.Combine(builder.Environment.ContentRootPath, "appsettings.Local.json"));
}

// Uygulama logu: konsol + günlük dönen dosya (logs/server-<tarih>.log).
var logFilePath = Path.Combine(builder.Environment.ContentRootPath, "logs", "server-.log");
builder.Services.AddSerilog(logger =>
{
    logger.ReadFrom.Configuration(builder.Configuration).WriteTo.Console();

    // Paralel testlerin her biri ayrı dosya açmasın diye test ortamında dosyaya yazılmaz.
    if (!builder.Environment.IsEnvironment("Testing"))
    {
        logger.WriteTo.File(logFilePath, rollingInterval: RollingInterval.Day);
    }
});

builder.Services.AddDbContext<AppDbContext>((services, options) =>
    AppDbContext.Configure(options, services.GetRequiredService<IConfiguration>().GetConnectionString("Default")));

builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.Section));
builder.Services.Configure<AuthRateLimitOptions>(builder.Configuration.GetSection(AuthRateLimitOptions.Section));

builder.Services.AddScoped<JwtTokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<ClassService>();
builder.Services.AddScoped<CategoryService>();
builder.Services.AddScoped<QuestionService>();

// [FİNAL] Runner: gcc ile derleme ve sınırlı çalıştırma. Yollar ve sınırlar appsettings.json "Runner" bölümünden gelir.
var runnerOptions = builder.Configuration.GetSection(RunnerOptions.SectionName).Get<RunnerOptions>() ?? new RunnerOptions();
if (!Path.IsPathRooted(runnerOptions.WorkRoot))
{
    runnerOptions.WorkRoot = Path.Combine(builder.Environment.ContentRootPath, runnerOptions.WorkRoot);
}

builder.Services.AddSingleton(runnerOptions);
builder.Services.AddSingleton(ProcessSandbox.ForCurrentPlatform());
builder.Services.AddSingleton(new ConcurrencyGate(runnerOptions.EffectiveParallelJobs));
builder.Services.AddSingleton<GccCompiler>();
builder.Services.AddSingleton<TestCaseRunner>();
builder.Services.AddSingleton<BenchmarkRunner>();
builder.Services.AddSingleton<ComplexityAnalyzer>();
builder.Services.AddScoped<CodingValidationService>();
builder.Services.AddScoped<CodingQuestionService>();
builder.Services.AddSingleton<CodeRunQueue>();
builder.Services.AddScoped<OfficialRunScheduler>();
builder.Services.AddScoped<CodeEvaluationService>();
builder.Services.AddSingleton<CodingGrader>();
builder.Services.AddHostedService<CodeRunWorker>();
builder.Services.AddScoped<ExamService>();
builder.Services.AddScoped<ResultService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<LogQueryService>();
builder.Services.AddScoped<ExamNotifier>();
builder.Services.AddScoped<StudentExamService>();
builder.Services.AddScoped<SubmissionService>();
builder.Services.AddSingleton<IGrader, MultipleChoiceGrader>();
builder.Services.AddSingleton<IGrader, ClassicGrader>();
builder.Services.AddScoped<GradingService>();
builder.Services.AddScoped<ExamCompletionService>();
builder.Services.AddScoped<ActivityRecorder>();
builder.Services.AddSingleton<ExamLogWriter>();
builder.Services.Configure<ExamTimerOptions>(builder.Configuration.GetSection(ExamTimerOptions.Section));
builder.Services.AddHostedService<ExamTimerService>();

// Yerel ağ: HTTPS, sunucu duyurusu ve gerçek zamanlı bildirimler.
builder.Services.Configure<DiscoveryOptions>(builder.Configuration.GetSection(DiscoveryOptions.Section));
builder.Services.AddSingleton<CertificateProvider>();
builder.Services.AddSingleton<ConnectionTracker>();
builder.Services.AddHostedService<DiscoveryBroadcaster>();
builder.Services.AddSignalR();

// 0.0.0.0: aynı ağdaki öğrenci bilgisayarları bağlanabilsin. Testlerdeki bellek içi sunucu bu ayarı kullanmaz.
var serverPort = builder.Configuration.GetValue("Server:Port", 5000);
builder.WebHost.ConfigureKestrel(kestrel =>
    kestrel.Listen(IPAddress.Any, serverPort, listen =>
        listen.UseHttps(kestrel.ApplicationServices.GetRequiredService<CertificateProvider>().Certificate)));

// JWT doğrulama. Hatalı veya süresi dolmuş token da diğer hatalarla aynı biçimde cevaplanır.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((options, jwt) =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            IssuerSigningKey = JwtTokenService.CreateKey(jwt.Value.SigningKey),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateIssuer = false,
            ValidateAudience = false,
            ClockSkew = TimeSpan.Zero,
            NameClaimType = JwtTokenService.NameClaim,
            RoleClaimType = JwtTokenService.RoleClaim
        };
        options.Events = new JwtBearerEvents
        {
            // Tarayıcı olmayan SignalR taşıyıcıları (WebSocket) token'ı sorgu dizesinde getirir.
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments(HubEvents.HubPath))
                {
                    context.Token = token;
                }

                return Task.CompletedTask;
            },
            OnChallenge = context =>
            {
                context.HandleResponse();
                return context.AuthenticateFailure is SecurityTokenExpiredException
                    ? ApiProblem.WriteAsync(context.HttpContext, StatusCodes.Status401Unauthorized, ErrorCodes.TokenExpired, "Oturum süresi doldu.")
                    : ApiProblem.WriteAsync(context.HttpContext, StatusCodes.Status401Unauthorized, ErrorCodes.TokenInvalid, "Oturum geçersiz.");
            },
            OnForbidden = context =>
                ApiProblem.WriteAsync(context.HttpContext, StatusCodes.Status403Forbidden, ErrorCodes.Forbidden, "Bu işlem için yetkiniz yok.")
        };
    });
builder.Services.AddAuthorization();

// Giriş uç noktalarında IP başına dakikalık deneme sınırı.
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy(AuthRateLimitOptions.PolicyName, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = context.RequestServices.GetRequiredService<IOptions<AuthRateLimitOptions>>().Value.AuthPermitPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
    options.OnRejected = (context, _) =>
        new ValueTask(ApiProblem.WriteAsync(context.HttpContext, StatusCodes.Status429TooManyRequests, ErrorCodes.RateLimit, "Çok fazla deneme yapıldı. Bir dakika sonra tekrar deneyin."));
});

builder.Services
    .AddControllers(options => options.Filters.Add<MustChangePasswordFilter>())
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    .ConfigureApiBehaviorOptions(options =>
        options.InvalidModelStateResponseFactory = _ => new ObjectResult(
            ApiProblem.Create(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRequest, "İstek biçimi hatalı veya eksik."))
        {
            StatusCode = StatusCodes.Status400BadRequest,
            ContentTypes = { "application/problem+json" }
        });

var app = builder.Build();

// Veritabanına ulaşılamazsa sunucu açılmaz; hata açıkça loglanır.
try
{
    await DatabaseInitializer.InitializeAsync(app.Services);
}
catch (Exception ex)
{
    app.Logger.LogCritical(ex, "Sunucu başlatılamadı: veritabanı hazırlanamadı. PostgreSQL servisini ve appsettings.Local.json dosyasını kontrol edin.");
    await app.DisposeAsync();
    throw;
}

// [F8] gcc yoksa sunucu yine açılır (şıklı/klasik sınavlar çalışır) ama kod soruları derlenemez: eğitmen sınavdan önce görsün.
if (ExecutableLocator.Find(runnerOptions.GccPath) is { } gcc)
{
    app.Logger.LogInformation("C derleyicisi: {Gcc}", gcc);
}
else
{
    app.Logger.LogWarning("C derleyicisi (gcc) bulunamadı: {GccPath}. Kod soruları derlenemez; appsettings.Local.json içinde Runner:GccPath ayarını yapın.", runnerOptions.GccPath);
}

// İstek logu en dışta: hatalar yanıta çevrildikten sonra gerçek durum kodunu yazar (401'i 500 göstermez).
app.UseSerilogRequestLogging();
app.UseMiddleware<ApiExceptionMiddleware>();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHub<ExamHub>(HubEvents.HubPath);

app.Run();

// Entegrasyon testlerindeki WebApplicationFactory<Program> bu sınıfa erişebilsin diye.
public partial class Program;
