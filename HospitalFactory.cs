// Створює лікарню: 5 лікарів і 4 палати (спочатку реанімації).
// У консольній версії це робив Program.CreateHospital.
static class HospitalFactory
{
    public static Hospital Create(ILogger logger)
    {
        var hospital = new Hospital(logger);

        hospital.AddDoctor(new Therapist("Петренко"));
        hospital.AddDoctor(new Therapist("Мельник"));
        hospital.AddDoctor(new Surgeon("Коваль"));
        hospital.AddDoctor(new Surgeon("Бондар"));
        hospital.AddDoctor(new Cardiologist("Шевченко"));

        hospital.AddWard(new IntensiveWard(1, 1));
        hospital.AddWard(new IntensiveWard(2, 1));
        hospital.AddWard(new GeneralWard(3, 2));
        hospital.AddWard(new GeneralWard(4, 2));

        return hospital;
    }
}
