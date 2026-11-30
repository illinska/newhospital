using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// Один успішно прочитаний рядок файлу
class PatientEntry
{
    public string Name { get; }
    public Disease Disease { get; }
    public int? Age { get; }
    public string? Gender { get; }
    public string? Phone { get; }
    public DateTime? AdmittedAt { get; }
    public PatientStatus? Status { get; }     // null = новий пацієнт, якого ще треба прийняти
    public int? WardNumber { get; }
    public string? DoctorName { get; }

    public PatientEntry(string name, Disease disease, int? age = null, string? gender = null,
                        string? phone = null, DateTime? admittedAt = null, PatientStatus? status = null,
                        int? wardNumber = null, string? doctorName = null)
    {
        Name = name;
        Disease = disease;
        Age = age;
        Gender = gender;
        Phone = phone;
        AdmittedAt = admittedAt;
        Status = status;
        WardNumber = wardNumber;
        DoctorName = doctorName;
    }
}

// Результат читання: що вдалося розпізнати і які рядки були помилковими
class PatientImport
{
    public List<PatientEntry> Entries { get; } = new();
    public List<string> Errors { get; } = new();
}

// Читає пацієнтів із текстового файлу. Один пацієнт = один рядок, поля через «;»:
//   Ім'я;Хвороба;Вік;Стать;Телефон;Дата прийому;Статус;Палата;Лікар
// Обов'язкові лише перші два. Решта необов'язкові (їх зазвичай записує сама програма).
// Порожні рядки та рядки, що починаються з #, пропускаються.
static class PatientFileReader
{
    public const char Separator = ';';
    private const int MaxColumns = 9;
    public const string DateFormat = "yyyy-MM-dd HH:mm";

    // Читає файл. Якщо файлу немає, кидає FileNotFoundException (обробляє той, хто викликає).
    public static PatientImport ReadFile(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Файл «{path}» не знайдено.", path);

        return Parse(File.ReadAllLines(path, Encoding.UTF8));
    }

    // Розбір рядків окремо від файлу, щоб його було легко тестувати
    public static PatientImport Parse(IEnumerable<string> lines)
    {
        var result = new PatientImport();
        int lineNumber = 0;

        foreach (string rawLine in lines)
        {
            lineNumber++;
            string line = rawLine.Trim();

            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            string[] parts = line.Split(Separator);
            if (parts.Length < 2 || parts.Length > MaxColumns ||
                string.IsNullOrWhiteSpace(parts[0]) ||
                string.IsNullOrWhiteSpace(parts[1]))
            {
                result.Errors.Add($"Рядок {lineNumber}: очікується «Ім'я{Separator}Хвороба{Separator}Вік{Separator}Стать{Separator}Телефон...» " +
                                  $"(мінімум Ім'я{Separator}Хвороба), а є «{line}».");
                continue;
            }

            // Добиваємо відсутні колонки порожніми значеннями
            var col = new string[MaxColumns];
            for (int i = 0; i < MaxColumns; i++)
                col[i] = i < parts.Length ? parts[i].Trim() : "";

            Disease? disease = Disease.Find(col[1]);
            if (disease == null)
            {
                result.Errors.Add($"Рядок {lineNumber}: невідома хвороба «{col[1]}».");
                continue;
            }

            if (!TryBuild(col, disease, out PatientEntry? entry, out string? error))
            {
                result.Errors.Add($"Рядок {lineNumber}: {error}");
                continue;
            }

            result.Entries.Add(entry!);
        }

        return result;
    }

    // Перетворює колонки рядка на PatientEntry, перевіряючи кожне поле
    private static bool TryBuild(string[] col, Disease disease, out PatientEntry? entry, out string? error)
    {
        entry = null;
        error = null;

        int? age = null;
        if (col[2].Length > 0)
        {
            if (!int.TryParse(col[2], out int parsedAge))
            {
                error = $"вік має бути цілим числом, а є «{col[2]}».";
                return false;
            }
            age = parsedAge;
        }

        string? gender, phone;
        try
        {
            Patient.ValidateAge(age);
            gender = Patient.NormalizeGender(col[3]);
            phone = Patient.NormalizePhone(col[4]);
        }
        catch (ArgumentException ex)
        {
            error = ex.Message;
            return false;
        }

        DateTime? admittedAt = null;
        if (col[5].Length > 0)
        {
            if (!DateTime.TryParseExact(col[5], DateFormat, CultureInfo.InvariantCulture,
                                        DateTimeStyles.None, out DateTime parsedDate))
            {
                error = $"дата має бути у форматі {DateFormat}, а є «{col[5]}».";
                return false;
            }
            admittedAt = parsedDate;
        }

        PatientStatus? status = null;
        if (col[6].Length > 0)
        {
            if (!PatientStatusExtensions.TryParse(col[6], out PatientStatus parsedStatus))
            {
                error = $"невідомий статус «{col[6]}» (є: У палаті, У черзі, Додому, Виписано).";
                return false;
            }
            status = parsedStatus;
        }

        int? ward = null;
        if (col[7].Length > 0)
        {
            if (!int.TryParse(col[7], out int parsedWard))
            {
                error = $"номер палати має бути числом, а є «{col[7]}».";
                return false;
            }
            ward = parsedWard;
        }

        if (status == PatientStatus.InWard && ward == null)
        {
            error = "для статусу «У палаті» потрібен номер палати.";
            return false;
        }

        string? doctor = col[8].Length > 0 ? col[8] : null;

        entry = new PatientEntry(col[0], disease, age, gender, phone, admittedAt, status, ward, doctor);
        return true;
    }
}
