using System;
using System.Collections.Generic;
using System.Globalization;

// Перетворює пацієнтів на рядки файлу (той самий формат, який читає PatientFileReader).
static class PatientFileWriter
{
    public const string Header =
        "# Ім'я;Хвороба;Вік;Стать;Телефон;Дата прийому;Статус;Палата;Лікар";

    public static IEnumerable<string> ToLines(IEnumerable<Patient> patients)
    {
        yield return "# Файл пацієнтів. Програма оновлює його сама; нового пацієнта можна дописати рядком: Ім'я;Хвороба;Вік;Стать;Телефон";
        yield return Header;

        foreach (Patient p in patients)
        {
            yield return string.Join(PatientFileReader.Separator, new[]
            {
                p.Name,
                p.Disease.Name,
                p.Age?.ToString() ?? "",
                p.Gender ?? "",
                p.Phone ?? "",
                p.AdmittedAt.ToString(PatientFileReader.DateFormat, CultureInfo.InvariantCulture),
                p.Status == PatientStatus.Registered ? "" : p.Status.ToUkrainian(),
                p.WardNumber?.ToString() ?? "",
                p.AttendingDoctor?.Name ?? "",
            });
        }
    }
}
