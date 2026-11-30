// Прості «пакунки» з даними: саме вони перетворюються на JSON і йдуть у браузер.

record PatientInfo(string Name, string Disease, int Severity);

record WardInfo(int Number, string Type, int Capacity, List<PatientInfo> Patients);

record DoctorInfo(string Name, string Specialty, int Treated);

// Повна інформація про пацієнта (рядок картотеки)
record PatientDetails(
    string Name, int? Age, string? Gender, string? Phone,
    string Disease, int Severity, string AdmittedAt, string Status, string? Doctor);

// Повний стан лікарні для відображення на сторінці
record HospitalState(
    List<WardInfo> Wards,
    List<PatientInfo> Waiting,
    List<DoctorInfo> Doctors,
    List<PatientDetails> Patients,
    List<string> Discharged);

// Тіла запитів від браузера
record AddPatientRequest(string? Name, string? Disease, int? Age, string? Gender, string? Phone);

record NameRequest(string? Name);

record FileRequest(string? File);
