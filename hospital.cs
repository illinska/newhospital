using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

// Лікарня: об'єднує палати, лікарів і чергу очікування та ухвалює рішення,
// чи можна прийняти пацієнта.
class Hospital
{
    private readonly List<Ward> wards = new();
    private readonly List<Doctor> doctors = new();
    private readonly WaitingRoom waiting = new();
    private readonly HashSet<string> inHospital = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> discharged = new();
    private readonly List<Patient> registry = new();   // усі пацієнти, які коли-небудь були прийняті (картотека)
    private readonly ILogger log;

    // Логер передається ззовні (залежність), за замовчуванням логування вимкнене
    public Hospital(ILogger? logger = null)
    {
        log = logger ?? new NullLogger();
    }

    public void AddWard(Ward ward) => wards.Add(ward);
    public void AddDoctor(Doctor doctor) => doctors.Add(doctor);

    // ---------- Прийом пацієнта (перевантаження: два варіанти виклику) ----------

    // Додаткові відомості про пацієнта (вік, стать, телефон) необов'язкові
    public AdmissionResult Admit(string name, Disease disease, int? age = null, string? gender = null, string? phone = null)
    {
        Patient patient;
        try
        {
            patient = new Patient(name, disease, age, gender, phone);
        }
        catch (ArgumentException ex)
        {
            log.Warn($"Пацієнта не створено (ім'я «{name}»): {ex.Message}");
            return new AdmissionResult(AdmissionStatus.Rejected, "НЕ МОЖНА прийняти: " + ex.Message);
        }
        return Admit(patient);
    }

    public AdmissionResult Admit(Patient patient)
    {
        AdmissionResult result = AdmitCore(patient);

        string entry = $"Прийом «{patient.Name}» ({patient.Disease.Name}, пріоритет {patient.Severity}): {result.Status}. {result.Message}";
        if (result.Status == AdmissionStatus.Rejected) log.Warn(entry);
        else log.Info(entry);

        if (result.Status != AdmissionStatus.Rejected) AutoSave();

        return result;
    }

    // Сама логіка прийому (без логування)
    private AdmissionResult AdmitCore(Patient patient)
    {
        // 1. Перевірки: чи взагалі можна прийняти
        if (inHospital.Contains(patient.Name))
            return new AdmissionResult(AdmissionStatus.Rejected,
                $"НЕ МОЖНА прийняти: пацієнт «{patient.Name}» уже є в лікарні.");

        if (PickDoctor(patient.Disease) == null)
            return new AdmissionResult(AdmissionStatus.Rejected,
                $"НЕ МОЖНА прийняти: у лікарні немає лікаря-{patient.Disease.RequiredSpecialty.ToUkrainian()}а для хвороби «{patient.Disease.Name}».");

        inHospital.Add(patient.Name);
        registry.Add(patient);

        // 2. Легкий стан (3-5): палата не потрібна
        if (patient.Severity >= 3)
        {
            StartTreatment(patient);
            inHospital.Remove(patient.Name);
            discharged.Add(patient.Name);
            patient.SetPlacement(PatientStatus.Home);
            return new AdmissionResult(AdmissionStatus.Outpatient,
                $"МОЖНА прийняти: «{patient.Disease.Name}» (пріоритет {patient.Severity}) не потребує палати. Огляд проведено, пацієнта відправлено додому.");
        }

        // 3. Важкий стан (1-2): потрібне ліжко. Спочатку шукаємо вільне
        Ward? freeWard = wards.FirstOrDefault(w => w.HasSpace && w.CanAccept(patient));
        if (freeWard != null)
        {
            freeWard.TryAdmit(patient);
            patient.SetPlacement(PatientStatus.InWard, freeWard.Number);
            StartTreatment(patient);
            return new AdmissionResult(AdmissionStatus.Admitted,
                $"МОЖНА прийняти: пацієнта покладено в палату {freeWard.Number} ({freeWard.Type}).");
        }

        // 4. Вільних місць немає: чи є менш терміновий пацієнт, якого можна перемістити?
        var victim = FindVictim(patient);
        if (victim != null)
        {
            Ward ward = victim.Value.Ward;
            Patient displaced = victim.Value.Patient;

            ward.Discharge(displaced);       // звільняємо ліжко
            waiting.Add(displaced);          // менш терміновий чекає в черзі
            ward.TryAdmit(patient);          // терміновий займає ліжко
            displaced.SetPlacement(PatientStatus.InQueue);
            patient.SetPlacement(PatientStatus.InWard, ward.Number);
            StartTreatment(patient);

            return new AdmissionResult(AdmissionStatus.AdmittedWithDisplacement,
                $"МОЖНА прийняти: пацієнта покладено в палату {ward.Number} ({ward.Type}). " +
                $"Вільних місць не було, тому менш терміновий пацієнт {displaced.Name} " +
                $"({displaced.Disease.Name}, пріоритет {displaced.Severity}) переведений у чергу очікування.");
        }

        // 5. Нікого не можна посунути: пацієнт чекає
        waiting.Add(patient);
        patient.SetPlacement(PatientStatus.InQueue);
        return new AdmissionResult(AdmissionStatus.Waiting,
            $"Прийняти ЗАРАЗ не можна: вільних місць немає, а менш термінових пацієнтів у палатах немає. " +
            $"Пацієнта поставлено в чергу очікування, позиція {waiting.PositionOf(patient)}.");
    }

    // ---------- Виписка ----------

    // Для консолі: друкує повідомлення й повертає успіх
    public bool Discharge(string name)
    {
        DischargeResult result = DischargeWithResult(name);
        Console.WriteLine(result.Message);
        return result.Success;
    }

    // Нічого не друкує, а повертає текст відповіді (його використовує і консоль, і веб)
    public DischargeResult DischargeWithResult(string name)
    {
        foreach (Ward ward in wards)
        {
            Patient? patient = ward.Discharge(name);
            if (patient == null) continue;

            inHospital.Remove(patient.Name);
            discharged.Add(patient.Name);
            patient.SetPlacement(PatientStatus.Discharged);
            var lines = new List<string>
            {
                $"Виписано: {patient.Name} із палати {ward.Number}. Місце звільнилось."
            };
            log.Info($"Виписано «{patient.Name}» із палати {ward.Number}.");

            // На звільнене місце йде найтерміновіший із черги, кого ця палата може прийняти
            Patient? next = waiting.FindFor(ward);
            if (next != null)
            {
                waiting.Remove(next);
                ward.TryAdmit(next);
                next.SetPlacement(PatientStatus.InWard, ward.Number);
                lines.Add($"З черги на це місце переведено: {next.Name} " +
                          $"({next.Disease.Name}, пріоритет {next.Severity}) -> палата {ward.Number}.");
                log.Info($"З черги переведено «{next.Name}» у палату {ward.Number}.");
                StartTreatment(next);
            }
            else
            {
                lines.Add("У черзі немає пацієнтів, яких можна покласти в цю палату.");
            }

            AutoSave();
            return new DischargeResult(true, string.Join(Environment.NewLine, lines));
        }

        string message = waiting.Patients.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ? $"«{name}» ще чекає в черзі й не лежить у палаті, виписувати нікого."
            : $"Пацієнта «{name}» немає в палатах.";
        log.Warn($"Спроба виписати «{name}», якого немає в палатах.");
        return new DischargeResult(false, message);
    }

    // ---------- Файл пацієнтів: зберегти і завантажити (один і той самий файл) ----------

    // Усі пацієнти (картотека), лише для читання
    public IReadOnlyList<Patient> Patients => registry;

    // Якщо шлях задано, файл оновлюється автоматично після кожного прийому і виписки
    public string? AutoSavePath { get; set; }

    private void AutoSave()
    {
        if (AutoSavePath != null) SavePatients(AutoSavePath);
    }

    // Записує всіх пацієнтів у файл. Повертає false, якщо записати не вдалося.
    public bool SavePatients(string path)
    {
        try
        {
            string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllLines(path, PatientFileWriter.ToLines(registry), Encoding.UTF8);
            log.Info($"Пацієнтів збережено у файл «{path}»: {registry.Count}.");
            return true;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
        {
            log.Error($"Не вдалося зберегти пацієнтів у «{path}»: {ex.Message}");
            return false;
        }
    }

    // Читає файл. Рядки зі статусом відновлюються як є (палата, черга, лікар),
    // рядки без статусу вважаються новими пацієнтами й приймаються як звичайно.
    // Якщо файлу немає, кидає FileNotFoundException.
    public LoadResult LoadPatients(string path)
    {
        PatientImport import = PatientFileReader.ReadFile(path);
        var result = new LoadResult();
        result.Errors.AddRange(import.Errors);

        string? savedPath = AutoSavePath;
        AutoSavePath = null;   // під час завантаження не перезаписуємо файл після кожного пацієнта
        try
        {
            foreach (PatientEntry entry in import.Entries)
            {
                if (entry.Status == null) AdmitFromFile(entry, result);
                else RestorePatient(entry, result);
            }
        }
        finally
        {
            AutoSavePath = savedPath;
        }

        foreach (string error in result.Errors)
            log.Warn($"Файл «{path}»: {error}");
        log.Info($"Завантажено файл «{path}»: нових {result.Added}, відновлено {result.Restored}, " +
                 $"пропущено {result.Skipped}, помилок {result.Errors.Count}.");

        // Якщо в робочому файлі є помилкові рядки, зберігаємо його копію до перезапису
        if (result.Errors.Count > 0 && IsAutoSaveFile(path))
            BackupFile(path, result);

        if (result.Added + result.Restored > 0) AutoSave();
        return result;
    }

    private void AdmitFromFile(PatientEntry entry, LoadResult result)
    {
        AdmissionResult admission = Admit(entry.Name, entry.Disease, entry.Age, entry.Gender, entry.Phone);
        result.Messages.Add($"{entry.Name}: {admission.Message}");
        if (admission.Status == AdmissionStatus.Rejected)
            result.Errors.Add($"«{entry.Name}» не прийнято: {admission.Message}");
        else
            result.Added++;
    }

    // Відновлює пацієнта точно так, як він був записаний у файлі
    private void RestorePatient(PatientEntry entry, LoadResult result)
    {
        DateTime admittedAt = entry.AdmittedAt ?? DateTime.Now;

        // Цей запис уже є в програмі (наприклад, файл завантажують вдруге)
        if (entry.AdmittedAt != null && registry.Any(p =>
                p.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase) &&
                p.AdmittedAt == new DateTime(admittedAt.Year, admittedAt.Month, admittedAt.Day, admittedAt.Hour, admittedAt.Minute, 0)))
        {
            result.Skipped++;
            return;
        }

        Patient patient;
        try
        {
            patient = new Patient(entry.Name, entry.Disease, entry.Age, entry.Gender, entry.Phone);
        }
        catch (ArgumentException ex)
        {
            result.Errors.Add($"«{entry.Name}»: {ex.Message}");
            return;
        }

        PatientStatus status = entry.Status!.Value;
        bool active = status == PatientStatus.InWard || status == PatientStatus.InQueue;

        if (active && inHospital.Contains(patient.Name))
        {
            result.Errors.Add($"«{entry.Name}»: пацієнт з таким іменем уже є в лікарні.");
            return;
        }

        switch (status)
        {
            case PatientStatus.InWard:
            {
                Ward? ward = wards.FirstOrDefault(w => w.Number == entry.WardNumber);
                if (ward == null)
                {
                    result.Errors.Add($"«{entry.Name}»: палати {entry.WardNumber} немає.");
                    return;
                }
                if (!ward.TryAdmit(patient))
                {
                    result.Errors.Add($"«{entry.Name}»: у палату {ward.Number} покласти неможливо (немає місця або вона не підходить).");
                    return;
                }
                break;
            }
            case PatientStatus.InQueue:
                waiting.Add(patient);
                break;
            default:   // Додому або Виписано: у палатах і черзі його немає
                discharged.Add(patient.Name);
                break;
        }

        patient.RestoreAdmittedAt(admittedAt);
        patient.SetPlacement(status, entry.WardNumber);
        if (active) inHospital.Add(patient.Name);
        registry.Add(patient);

        if (!string.IsNullOrEmpty(entry.DoctorName))
        {
            Doctor? doctor = doctors.FirstOrDefault(d => d.Name.Equals(entry.DoctorName, StringComparison.OrdinalIgnoreCase));
            if (doctor != null)
            {
                patient.AssignDoctor(doctor);
                doctor.AddTreated(patient.Name);
            }
            else
            {
                result.Errors.Add($"«{entry.Name}»: лікаря «{entry.DoctorName}» у лікарні немає (пацієнта відновлено без лікаря).");
            }
        }

        result.Restored++;
    }

    private bool IsAutoSaveFile(string path) =>
        AutoSavePath != null &&
        string.Equals(Path.GetFullPath(AutoSavePath), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);

    private void BackupFile(string path, LoadResult result)
    {
        try
        {
            File.Copy(path, path + ".bak", true);
            result.Messages.Add($"У файлі були помилкові рядки, тому його копію збережено: {path}.bak");
            log.Warn($"Створено резервну копію «{path}.bak».");
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            log.Warn($"Не вдалося створити резервну копію «{path}»: {ex.Message}");
        }
    }

    // Друкує картотеку: повна інформація про кожного пацієнта
    public void PrintPatients()
    {
        if (registry.Count == 0)
        {
            Console.WriteLine("Картотека порожня.");
            return;
        }

        Console.WriteLine($"Картотека пацієнтів ({registry.Count}):");
        foreach (Patient patient in registry)
        {
            Console.WriteLine();
            Console.WriteLine(patient.DescribeFull());
        }
    }

    // ---------- Стан лікарні для веб-сторінки ----------

    public HospitalState GetState() => new(
        wards.Select(w => new WardInfo(w.Number, w.Type, w.Capacity, w.Patients.Select(ToInfo).ToList())).ToList(),
        waiting.Patients.Select(ToInfo).ToList(),
        doctors.Select(d => new DoctorInfo(d.Name, d.Specialty.ToUkrainian(), d.Treated.Count)).ToList(),
        registry.Select(ToDetails).ToList(),
        discharged.ToList());

    private static PatientInfo ToInfo(Patient p) => new(p.Name, p.Disease.Name, p.Severity);

    private static PatientDetails ToDetails(Patient p) => new(
        p.Name, p.Age, p.Gender, p.Phone, p.Disease.Name, p.Severity,
        p.AdmittedAt.ToString(PatientFileReader.DateFormat), p.StatusText,
        p.AttendingDoctor != null ? $"{p.AttendingDoctor.Name} ({p.AttendingDoctor.Specialty.ToUkrainian()})" : null);

    // ---------- Виведення (поліморфізм через IPrintable) ----------

    public void PrintWards()
    {
        Console.WriteLine("Палати:");
        PrintAll(wards);
    }

    public void PrintWaiting() => waiting.Print();

    public void PrintReport() => Console.Write(BuildReport());

    // Звіт збирається в рядок, щоб його можна було і вивести в консоль, і записати у файл
    public string BuildReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== Звіт ===");
        sb.AppendLine("Палати:");
        foreach (Ward ward in wards)
            sb.AppendLine(ward.Describe());
        sb.AppendLine(waiting.Describe());
        sb.AppendLine("Лікарі:");
        foreach (Doctor doctor in doctors)
            sb.AppendLine(doctor.Describe());
        sb.AppendLine("Виписано: " + (discharged.Count > 0 ? string.Join(", ", discharged) : "ніхто"));
        return sb.ToString();
    }

    // Записує звіт у текстовий файл. Повертає false, якщо записати не вдалося.
    public bool SaveReport(string path)
    {
        try
        {
            string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllText(path, BuildReport(), Encoding.UTF8);
            log.Info($"Звіт збережено у файл «{path}».");
            return true;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
        {
            log.Error($"Не вдалося зберегти звіт у «{path}»: {ex.Message}");
            return false;
        }
    }

    // Приймає будь-які об'єкти, що реалізують IPrintable: палати, лікарів...
    private static void PrintAll(IEnumerable<IPrintable> items)
    {
        foreach (IPrintable item in items)
            item.Print();
    }

    // ---------- Допоміжні методи ----------

    // Лікар потрібної спеціальності з найменшим навантаженням
    private Doctor? PickDoctor(Disease disease) =>
        doctors.Where(d => d.CanTreat(disease)).OrderBy(d => d.Treated.Count).FirstOrDefault();

    // Лікар приймає пацієнта лише один раз (навіть якщо пацієнта переміщували)
    private void StartTreatment(Patient patient)
    {
        if (patient.AttendingDoctor != null) return;
        Doctor? doctor = PickDoctor(patient.Disease);
        if (doctor == null) return;
        doctor.Treat(patient);
        patient.AssignDoctor(doctor);
    }

    // Найменш терміновий пацієнт у палатах, яка підходить новачку,
    // і якщо він МЕНШ терміновий за новачка (пріоритет рівний не посуваємо)
    private (Ward Ward, Patient Patient)? FindVictim(Patient newcomer)
    {
        var candidates = wards
            .Where(w => w.CanAccept(newcomer))
            .SelectMany(w => w.Patients
                .Where(p => p.Severity > newcomer.Severity)
                .Select(p => (Ward: w, Patient: p)))
            .OrderByDescending(x => x.Patient.Severity)   // найменш терміновий
            .ThenByDescending(x => x.Patient.Id)          // а з рівних той, хто прийшов пізніше
            .ToList();

        if (candidates.Count == 0) return null;
        return candidates[0];
    }
}
