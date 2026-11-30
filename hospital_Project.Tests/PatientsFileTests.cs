// Один файл для введення і виведення: зберегти -> завантажити -> стан той самий
public class PatientsFileTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "patients_file_tests_" + Guid.NewGuid());
    private string FilePath => Path.Combine(dir, "patients.txt");

    public PatientsFileTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    private static Hospital Filled(ILogger? logger = null)
    {
        Hospital hospital = TestData.SmallHospital(logger);
        hospital.Admit("Марія", TestData.Infarct, 63, "ж", "+380504445566");   // реанімація
        hospital.Admit("Олег", TestData.Pneumonia, 45, "ч");                    // звичайна палата
        hospital.Admit("Андрій", TestData.Appendicitis, 19, "ч");               // витісняє Олега в чергу
        hospital.Admit("Тарас", TestData.Flu, 24, "ч");                         // додому
        return hospital;
    }

    // ---------- Збереження ----------

    [Fact]
    public void SavePatients_WritesHeaderAndAllPatientsWithDetails()
    {
        Hospital hospital = Filled();

        Assert.True(hospital.SavePatients(FilePath));

        string[] lines = File.ReadAllLines(FilePath);
        Assert.Contains(lines, l => l.StartsWith("# Ім'я;Хвороба;Вік;Стать;Телефон;Дата прийому;Статус;Палата;Лікар"));
        string maria = Assert.Single(lines, l => l.StartsWith("Марія;"));
        Assert.Contains(";63;ж;+380504445566;", maria);
        Assert.Contains(";У палаті;1;Шевченко", maria);
        Assert.Contains(";У черзі;;Петренко", Assert.Single(lines, l => l.StartsWith("Олег;")));
        Assert.Contains(";Додому;;", Assert.Single(lines, l => l.StartsWith("Тарас;")));
    }

    [Fact]
    public void AutoSave_FileIsUpdatedAfterEveryAdmitAndDischarge()
    {
        Hospital hospital = TestData.SmallHospital();
        hospital.AutoSavePath = FilePath;

        hospital.Admit("Марія", TestData.Infarct, 63, "ж");
        Assert.Contains(File.ReadAllLines(FilePath), l => l.StartsWith("Марія;") && l.Contains(";У палаті;1;"));

        hospital.Discharge("Марія");
        Assert.Contains(File.ReadAllLines(FilePath), l => l.StartsWith("Марія;") && l.Contains(";Виписано;"));
    }

    [Fact]
    public void SavePatients_InvalidPath_ReturnsFalse_AndLogsError()
    {
        var logger = new ListLogger();
        Hospital hospital = Filled(logger);

        bool saved = hospital.SavePatients("bad\0path.txt");

        Assert.False(saved);
        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Error);
    }

    // ---------- Відновлення ----------

    [Fact]
    public void LoadPatients_RestoresExactSameState_AsSaved()
    {
        Hospital original = Filled();
        original.SavePatients(FilePath);

        Hospital restored = TestData.SmallHospital();
        LoadResult result = restored.LoadPatients(FilePath);

        Assert.Equal(4, result.Restored);
        Assert.Equal(0, result.Added);
        Assert.Empty(result.Errors);
        Assert.Equal(original.BuildReport(), restored.BuildReport());   // палати, черга, лікарі, виписані
    }

    [Fact]
    public void LoadPatients_RestoresDetailsAndDoctor()
    {
        Hospital original = Filled();
        original.SavePatients(FilePath);

        Hospital restored = TestData.SmallHospital();
        restored.LoadPatients(FilePath);

        Patient maria = restored.Patients.First(p => p.Name == "Марія");
        Assert.Equal(63, maria.Age);
        Assert.Equal("ж", maria.Gender);
        Assert.Equal("+380504445566", maria.Phone);
        Assert.Equal(PatientStatus.InWard, maria.Status);
        Assert.Equal(1, maria.WardNumber);
        Assert.Equal("Шевченко", maria.AttendingDoctor!.Name);
        Assert.Equal(original.Patients.First(p => p.Name == "Марія").AdmittedAt, maria.AdmittedAt);
    }

    [Fact]
    public void LoadPatients_SameFileTwice_SkipsAlreadyKnownPatients()
    {
        Hospital original = Filled();
        original.SavePatients(FilePath);
        Hospital restored = TestData.SmallHospital();
        restored.LoadPatients(FilePath);

        LoadResult second = restored.LoadPatients(FilePath);

        Assert.Equal(4, second.Skipped);
        Assert.Equal(0, second.Restored);
        Assert.Equal(4, restored.Patients.Count);
    }

    [Fact]
    public void LoadPatients_RowsWithoutStatus_AreAdmittedAsNewPatients()
    {
        File.WriteAllLines(FilePath, new[]
        {
            "# нові пацієнти",
            "Марія;Інфаркт міокарда;63;ж;+380504445566",
            "Тарас;Грип;24;ч",
        });
        Hospital hospital = TestData.SmallHospital();

        LoadResult result = hospital.LoadPatients(FilePath);

        Assert.Equal(2, result.Added);
        Assert.Equal(63, hospital.Patients.First(p => p.Name == "Марія").Age);
        Assert.Equal(PatientStatus.InWard, hospital.Patients.First(p => p.Name == "Марія").Status);
        Assert.Equal(PatientStatus.Home, hospital.Patients.First(p => p.Name == "Тарас").Status);
    }

    [Fact]
    public void LoadPatients_WithAutoSave_RewritesFileWithStatuses()
    {
        File.WriteAllLines(FilePath, new[] { "Марія;Інфаркт міокарда;63;ж" });
        Hospital hospital = TestData.SmallHospital();
        hospital.AutoSavePath = FilePath;

        hospital.LoadPatients(FilePath);

        // той самий файл тепер містить статус, палату й лікаря
        Assert.Contains(File.ReadAllLines(FilePath), l => l.StartsWith("Марія;") && l.Contains(";У палаті;1;Шевченко"));
    }

    [Fact]
    public void LoadPatients_UnknownWard_ReportsError_AndSkipsPatient()
    {
        File.WriteAllLines(FilePath, new[] { "Марія;Інфаркт міокарда;63;ж;;2026-11-25 10:00;У палаті;99;Шевченко" });
        Hospital hospital = TestData.SmallHospital();

        LoadResult result = hospital.LoadPatients(FilePath);

        Assert.Equal(0, result.Restored);
        Assert.Contains(result.Errors, e => e.Contains("палати 99 немає"));
        Assert.Empty(hospital.Patients);
    }

    [Fact]
    public void LoadPatients_UnknownDoctor_RestoresPatient_ButReportsError()
    {
        File.WriteAllLines(FilePath, new[] { "Марія;Інфаркт міокарда;63;ж;;2026-11-25 10:00;У палаті;1;Невідомий" });
        Hospital hospital = TestData.SmallHospital();

        LoadResult result = hospital.LoadPatients(FilePath);

        Assert.Equal(1, result.Restored);
        Assert.Contains(result.Errors, e => e.Contains("лікаря «Невідомий»"));
        Assert.Null(hospital.Patients[0].AttendingDoctor);
    }

    [Fact]
    public void LoadPatients_ErrorsInWorkingFile_CreateBackupCopy()
    {
        File.WriteAllLines(FilePath, new[] { "Марія;Інфаркт міокарда;63;ж", "Це;Невідома хвороба" });
        Hospital hospital = TestData.SmallHospital();
        hospital.AutoSavePath = FilePath;

        hospital.LoadPatients(FilePath);

        Assert.True(File.Exists(FilePath + ".bak"));
        Assert.Contains("Невідома хвороба", File.ReadAllText(FilePath + ".bak"));
    }

    [Fact]
    public void LoadPatients_MissingFile_ThrowsFileNotFound()
    {
        Hospital hospital = TestData.SmallHospital();

        Assert.Throws<FileNotFoundException>(() => hospital.LoadPatients(Path.Combine(dir, "немає.txt")));
    }

    // ---------- Читання нових колонок ----------

    [Fact]
    public void Parse_FullRow_ReadsAllColumns()
    {
        var import = PatientFileReader.Parse(new[]
        {
            "Марія;Інфаркт міокарда;63;ж;+380504445566;2026-11-25 10:30;У палаті;1;Шевченко"
        });

        Assert.Empty(import.Errors);
        PatientEntry entry = Assert.Single(import.Entries);
        Assert.Equal(63, entry.Age);
        Assert.Equal("ж", entry.Gender);
        Assert.Equal("+380504445566", entry.Phone);
        Assert.Equal(new DateTime(2026, 11, 25, 10, 30, 0), entry.AdmittedAt);
        Assert.Equal(PatientStatus.InWard, entry.Status);
        Assert.Equal(1, entry.WardNumber);
        Assert.Equal("Шевченко", entry.DoctorName);
    }

    [Theory]
    [InlineData("Олег;Грип;abc", "вік")]                                   // вік не число
    [InlineData("Олег;Грип;200", "Вік має бути")]                          // вік поза діапазоном
    [InlineData("Олег;Грип;30;x", "Стать")]                                // неправильна стать
    [InlineData("Олег;Грип;30;ч;abc", "Телефон")]                          // неправильний телефон
    [InlineData("Олег;Грип;30;ч;;вчора", "дата")]                          // неправильна дата
    [InlineData("Олег;Грип;30;ч;;2026-11-25 10:00;Невідомо", "статус")]    // невідомий статус
    [InlineData("Олег;Грип;30;ч;;2026-11-25 10:00;У палаті", "палати")]    // «У палаті» без номера
    public void Parse_BadColumn_AddsErrorWithLineNumber(string line, string expectedPart)
    {
        var import = PatientFileReader.Parse(new[] { line });

        Assert.Empty(import.Entries);
        string error = Assert.Single(import.Errors);
        Assert.Contains("Рядок 1", error);
        Assert.Contains(expectedPart, error);
    }
}
