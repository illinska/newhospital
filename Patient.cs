using System;
using System.Text.RegularExpressions;

// Пацієнт успадковує Person (отримує Name) і реалізує IComparable:
// пацієнтів можна порівнювати й сортувати за терміновістю.
class Patient : Person, IComparable<Patient>
{
    private static int nextId = 1;      // static: лічильник спільний для всіх пацієнтів
    private static readonly Regex PhonePattern = new(@"^\+?[0-9][0-9 ()\-]{4,19}$");

    public int Id { get; }              // порядковий номер реєстрації
    public Disease Disease { get; }
    public int Severity => Disease.Severity;   // терміновість береться з хвороби

    // Додаткові відомості про пацієнта (вказувати їх необов'язково)
    public int? Age { get; }            // вік, роки
    public string? Gender { get; }      // "ч" або "ж"
    public string? Phone { get; }       // телефон

    public DateTime AdmittedAt { get; private set; } = TruncateToMinute(DateTime.Now);   // коли звернувся
    public PatientStatus Status { get; private set; } = PatientStatus.Registered;        // де зараз
    public int? WardNumber { get; private set; }                                          // номер палати (якщо в палаті)
    public Doctor? AttendingDoctor { get; private set; }   // змінити можна лише всередині класу

    public Patient(string name, Disease disease, int? age = null, string? gender = null, string? phone = null)
        : base(name)
    {
        Disease = disease ?? throw new ArgumentNullException(nameof(disease));

        // «;» розділяє поля у файлі, тому в імені його не можна
        if (Name.Contains(';') || Name.Contains('\n') || Name.Contains('\r'))
            throw new ArgumentException("Ім'я не може містити символ «;» або перенос рядка.");

        ValidateAge(age);
        Age = age;
        Gender = NormalizeGender(gender);
        Phone = NormalizePhone(phone);
        Id = nextId++;
    }

    public override string Role => "Пацієнт";

    // Перевизначення віртуального методу батька
    public override string Describe() =>
        $"{Role} {Name}, хвороба: {Disease.Name}, пріоритет {Severity}";

    // Текст про стан: «У палаті 3», «У черзі», «Додому», «Виписано»
    public string StatusText =>
        Status == PatientStatus.InWard && WardNumber != null
            ? $"У палаті {WardNumber}"
            : Status.ToUkrainian();

    // Повна «картка» пацієнта: усі відомості, кілька рядків
    public string DescribeFull()
    {
        string doctor = AttendingDoctor != null
            ? $"{AttendingDoctor.Name} ({AttendingDoctor.Specialty.ToUkrainian()})"
            : "ще не призначено";

        return string.Join(Environment.NewLine, new[]
        {
            $"Пацієнт: {Name}",
            $"  Вік: {(Age != null ? Age.ToString() : "не вказано")}",
            $"  Стать: {(Gender == "ч" ? "чоловіча" : Gender == "ж" ? "жіноча" : "не вказано")}",
            $"  Телефон: {Phone ?? "не вказано"}",
            $"  Хвороба: {Disease.Name} (пріоритет {Severity})",
            $"  Дата прийому: {AdmittedAt:yyyy-MM-dd HH:mm}",
            $"  Статус: {StatusText}",
            $"  Лікар: {doctor}",
        });
    }

    public void AssignDoctor(Doctor doctor) => AttendingDoctor = doctor;

    // Лікарня змінює статус, коли пацієнта кладуть у палату, ставлять у чергу, виписують
    public void SetPlacement(PatientStatus status, int? wardNumber = null)
    {
        Status = status;
        WardNumber = status == PatientStatus.InWard ? wardNumber : null;
    }

    // Використовується, коли пацієнта відновлюють із файлу
    public void RestoreAdmittedAt(DateTime value) => AdmittedAt = TruncateToMinute(value);

    // Спочатку терміновіший (менше число), при рівності той, хто прийшов раніше
    public int CompareTo(Patient? other)
    {
        if (other == null) return 1;
        int bySeverity = Severity.CompareTo(other.Severity);
        return bySeverity != 0 ? bySeverity : Id.CompareTo(other.Id);
    }

    // ---------- Перевірка додаткових полів (використовує і читання з файлу) ----------

    public static void ValidateAge(int? age)
    {
        if (age is < 0 or > 120)
            throw new ArgumentException("Вік має бути від 0 до 120.");
    }

    // Порожнє значення означає «не вказано»; дозволено лише «ч» або «ж»
    public static string? NormalizeGender(string? gender)
    {
        if (string.IsNullOrWhiteSpace(gender)) return null;
        switch (gender.Trim().ToLowerInvariant())
        {
            case "ч": return "ч";
            case "ж": return "ж";
            default: throw new ArgumentException("Стать вказується буквою «ч» або «ж».");
        }
    }

    public static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        string value = phone.Trim();
        if (!PhonePattern.IsMatch(value))
            throw new ArgumentException("Телефон: 5-20 символів (цифри, пробіли, дужки, дефіс), може починатися з «+».");
        return value;
    }

    private static DateTime TruncateToMinute(DateTime d) =>
        new DateTime(d.Year, d.Month, d.Day, d.Hour, d.Minute, 0);
}
