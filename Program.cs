using System.Text;

// Веб-сервер лікарні (ASP.NET Core, minimal API).
// Браузер (HTML + JavaScript) надсилає запити на адреси /api/..., сервер викликає
// ту саму логіку Hospital, що працювала в консолі, і повертає результат у форматі JSON.

Console.OutputEncoding = Encoding.UTF8;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5000");
var app = builder.Build();

string root = app.Environment.ContentRootPath;                       // папка проєкту
string dataFile = Path.Combine(root, "patients.txt");                // ЄДИНИЙ файл пацієнтів (читаємо і пишемо)
string reportFile = Path.Combine(root, "report.txt");                // сюди зберігається звіт

ILogger logger = new FileLogger(Path.Combine(root, "logs", "hospital.log"));
Hospital hospital = HospitalFactory.Create(logger);
object sync = new();   // запити можуть приходити одночасно, тому доступ до лікарні по одному

logger.Info("Веб-сервер запущено.");

// При запуску відновлюємо пацієнтів із patients.txt, далі файл оновлюється автоматично
if (File.Exists(dataFile))
{
    try
    {
        hospital.LoadPatients(dataFile);
    }
    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
    {
        logger.Error($"Не вдалося прочитати «{dataFile}»: {ex.Message}");
    }
}
hospital.AutoSavePath = dataFile;
hospital.SavePatients(dataFile);

// Дозволяє працювати лише з файлами в папці проєкту (без шляхів на кшталт ..\..)
string ResolveFile(string? name, string fallback) =>
    Path.Combine(root, Path.GetFileName(string.IsNullOrWhiteSpace(name) ? fallback : name.Trim()));

// Віддає сторінку wwwroot/index.html
app.UseDefaultFiles();
app.UseStaticFiles();

// ---------- Довідник хвороб ----------
app.MapGet("/api/diseases", () =>
    Disease.Catalog.Select(d => new
    {
        name = d.Name,
        severity = d.Severity,
        specialty = d.RequiredSpecialty.ToUkrainian()
    }));

// ---------- Поточний стан: палати, черга, лікарі, картотека пацієнтів ----------
app.MapGet("/api/state", () =>
{
    lock (sync) return Results.Ok(hospital.GetState());
});

// ---------- Додати пацієнта ----------
app.MapPost("/api/patients", (AddPatientRequest request) =>
{
    if (string.IsNullOrWhiteSpace(request.Name))
        return Results.BadRequest(new { message = "Ім'я не може бути порожнім." });

    Disease? disease = Disease.Find(request.Disease ?? "");
    if (disease == null)
        return Results.BadRequest(new { message = "Оберіть хворобу зі списку." });

    lock (sync)
    {
        // Admit сам перевіряє вік, стать і телефон та автоматично оновлює patients.txt
        AdmissionResult result = hospital.Admit(request.Name, disease, request.Age, request.Gender, request.Phone);
        return Results.Ok(new
        {
            status = result.Status.ToString(),
            message = result.Message,
            admittedNow = result.CanBeAdmittedNow
        });
    }
});

// ---------- Виписати пацієнта ----------
app.MapPost("/api/discharge", (NameRequest request) =>
{
    if (string.IsNullOrWhiteSpace(request.Name))
        return Results.BadRequest(new { message = "Вкажіть ім'я пацієнта." });

    lock (sync)
    {
        DischargeResult result = hospital.DischargeWithResult(request.Name.Trim());
        return Results.Ok(new { success = result.Success, message = result.Message });
    }
});

// ---------- «Ввести»: завантажити пацієнтів з файлу ----------
app.MapPost("/api/load-file", (FileRequest? request) =>
{
    string path = ResolveFile(request?.File, "patients.txt");
    lock (sync)
    {
        try
        {
            LoadResult result = hospital.LoadPatients(path);
            return Results.Ok(new
            {
                file = Path.GetFileName(path),
                added = result.Added,
                restored = result.Restored,
                skipped = result.Skipped,
                messages = result.Messages,
                errors = result.Errors
            });
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            logger.Error($"Не вдалося прочитати файл «{path}»: {ex.Message}");
            return Results.BadRequest(new { message = "Не вдалося прочитати файл: " + ex.Message });
        }
    }
});

// ---------- «Вивести»: зберегти пацієнтів у файл ----------
app.MapPost("/api/save-file", (FileRequest? request) =>
{
    string path = ResolveFile(request?.File, "patients.txt");
    lock (sync)
    {
        return hospital.SavePatients(path)
            ? Results.Ok(new { saved = true, path })
            : Results.BadRequest(new { message = "Не вдалося зберегти файл (подробиці в журналі)." });
    }
});

// ---------- Звіт ----------
app.MapGet("/api/report", () =>
{
    lock (sync) return Results.Text(hospital.BuildReport(), "text/plain; charset=utf-8");
});

app.MapPost("/api/save-report", () =>
{
    lock (sync)
    {
        return hospital.SaveReport(reportFile)
            ? Results.Ok(new { saved = true, path = reportFile })
            : Results.BadRequest(new { message = "Не вдалося зберегти звіт (подробиці в журналі)." });
    }
});

app.Run();
