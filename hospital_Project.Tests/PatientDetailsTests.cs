public class PatientDetailsTests
{
    [Fact]
    public void Constructor_StoresAgeGenderAndPhone()
    {
        var patient = new Patient("Олег", TestData.Pneumonia, 45, "Ч", " +380501112233 ");

        Assert.Equal(45, patient.Age);
        Assert.Equal("ч", patient.Gender);               // нормалізується до малої літери
        Assert.Equal("+380501112233", patient.Phone);    // зайві пробіли обрізаються
    }

    [Fact]
    public void Constructor_DetailsAreOptional()
    {
        var patient = new Patient("Олег", TestData.Pneumonia);

        Assert.Null(patient.Age);
        Assert.Null(patient.Gender);
        Assert.Null(patient.Phone);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(121)]
    public void Constructor_AgeOutOfRange_Throws(int age)
    {
        Assert.Throws<ArgumentException>(() => new Patient("Олег", TestData.Pneumonia, age));
    }

    [Fact]
    public void Constructor_WrongGender_Throws()
    {
        Assert.Throws<ArgumentException>(() => new Patient("Олег", TestData.Pneumonia, 30, "x"));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("12")]
    [InlineData("+38 (050) 111;22")]
    public void Constructor_WrongPhone_Throws(string phone)
    {
        Assert.Throws<ArgumentException>(() => new Patient("Олег", TestData.Pneumonia, 30, "ч", phone));
    }

    [Fact]
    public void Constructor_SemicolonInName_Throws()
    {
        Assert.Throws<ArgumentException>(() => new Patient("Олег;Іван", TestData.Flu));
    }

    [Fact]
    public void SetPlacement_InWard_KeepsWardNumber_OtherStatusesDropIt()
    {
        var patient = new Patient("Олег", TestData.Pneumonia);

        patient.SetPlacement(PatientStatus.InWard, 3);
        Assert.Equal("У палаті 3", patient.StatusText);

        patient.SetPlacement(PatientStatus.InQueue, 3);
        Assert.Null(patient.WardNumber);
        Assert.Equal("У черзі", patient.StatusText);
    }

    [Fact]
    public void DescribeFull_ContainsAllInformation()
    {
        var patient = new Patient("Олег", TestData.Pneumonia, 45, "ч", "+380501112233");
        patient.AssignDoctor(new Therapist("Петренко"));
        patient.SetPlacement(PatientStatus.InWard, 3);

        string text = patient.DescribeFull();

        Assert.Contains("Олег", text);
        Assert.Contains("45", text);
        Assert.Contains("чоловіча", text);
        Assert.Contains("+380501112233", text);
        Assert.Contains("Пневмонія", text);
        Assert.Contains("У палаті 3", text);
        Assert.Contains("Петренко (терапевт)", text);
    }

    [Fact]
    public void Hospital_FillsStatusWardAndDoctor_ForAdmittedPatient()
    {
        Hospital hospital = TestData.SmallHospital();

        hospital.Admit("Марія", TestData.Infarct, 63, "ж");

        Patient patient = Assert.Single(hospital.Patients);
        Assert.Equal(PatientStatus.InWard, patient.Status);
        Assert.Equal(1, patient.WardNumber);
        Assert.Equal("Шевченко", patient.AttendingDoctor!.Name);
    }

    [Fact]
    public void Hospital_TracksStatuses_Home_Queue_Discharged()
    {
        Hospital hospital = TestData.SmallHospital();
        hospital.Admit("Марія", TestData.Infarct);
        hospital.Admit("Андрій", TestData.Appendicitis);
        hospital.Admit("Богдан", TestData.Appendicitis);   // у черзі
        hospital.Admit("Тарас", TestData.Flu);             // додому

        Patient Find(string name) => hospital.Patients.First(p => p.Name == name);
        Assert.Equal(PatientStatus.InQueue, Find("Богдан").Status);
        Assert.Equal(PatientStatus.Home, Find("Тарас").Status);

        hospital.Discharge("Марія");

        Assert.Equal(PatientStatus.Discharged, Find("Марія").Status);
        Assert.Equal(PatientStatus.InWard, Find("Богдан").Status);   // зайняв місце з черги
        Assert.Equal(1, Find("Богдан").WardNumber);
    }

    [Fact]
    public void Hospital_RejectedPatient_IsNotInRegistry()
    {
        Hospital hospital = TestData.SmallHospital();

        hospital.Admit("Олег", TestData.Flu, age: 200);   // некоректний вік

        Assert.Empty(hospital.Patients);
    }
}
