// Де зараз пацієнт
enum PatientStatus
{
    Registered,   // щойно зареєстрований (тимчасовий стан під час прийому)
    InWard,       // лежить у палаті
    InQueue,      // чекає в черзі
    Home,         // оглянутий і відправлений додому (палата не потрібна)
    Discharged    // виписаний із палати
}

static class PatientStatusExtensions
{
    // Текст для екрана і для файлу
    public static string ToUkrainian(this PatientStatus status)
    {
        switch (status)
        {
            case PatientStatus.InWard: return "У палаті";
            case PatientStatus.InQueue: return "У черзі";
            case PatientStatus.Home: return "Додому";
            case PatientStatus.Discharged: return "Виписано";
            default: return "Зареєстровано";
        }
    }

    // Розпізнає статус, записаний у файлі (лише чотири остаточні)
    public static bool TryParse(string text, out PatientStatus status)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "у палаті": status = PatientStatus.InWard; return true;
            case "у черзі": status = PatientStatus.InQueue; return true;
            case "додому": status = PatientStatus.Home; return true;
            case "виписано": status = PatientStatus.Discharged; return true;
            default: status = PatientStatus.Registered; return false;
        }
    }
}
