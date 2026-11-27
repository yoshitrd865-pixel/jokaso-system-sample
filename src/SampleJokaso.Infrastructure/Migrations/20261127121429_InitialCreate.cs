using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SampleJokaso.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AppUsers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Username = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    PasswordHash = table.Column<string>(type: "TEXT", nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Role = table.Column<int>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LastLoginAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    TotpSecret = table.Column<string>(type: "TEXT", nullable: true),
                    TotpEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    TotpLastStep = table.Column<long>(type: "INTEGER", nullable: false),
                    TotpStamp = table.Column<string>(type: "TEXT", nullable: true),
                    RecoveryHashes = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppUsers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AuditLogs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    At = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UserName = table.Column<string>(type: "TEXT", nullable: false),
                    Action = table.Column<string>(type: "TEXT", nullable: false),
                    Target = table.Column<string>(type: "TEXT", nullable: false),
                    Detail = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "BlowerModelOptions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BlowerModelOptions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ContractorMaster",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Phone = table.Column<string>(type: "TEXT", nullable: true),
                    ContactPerson = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractorMaster", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "JokasoModelMaster",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Maker = table.Column<string>(type: "TEXT", nullable: false),
                    ModelName = table.Column<string>(type: "TEXT", nullable: false),
                    TreatmentType = table.Column<string>(type: "TEXT", nullable: false),
                    OtherBasePattern = table.Column<string>(type: "TEXT", nullable: true),
                    Chamber1Name = table.Column<string>(type: "TEXT", nullable: true),
                    Chamber2Name = table.Column<string>(type: "TEXT", nullable: true),
                    Chamber3Name = table.Column<string>(type: "TEXT", nullable: true),
                    Chamber4Name = table.Column<string>(type: "TEXT", nullable: true),
                    Chamber5Name = table.Column<string>(type: "TEXT", nullable: true),
                    Chamber6Name = table.Column<string>(type: "TEXT", nullable: true),
                    Chamber1Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    Chamber2Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    Chamber3Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    Chamber4Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    Chamber5Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    Chamber6Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    Chamber3Kind = table.Column<string>(type: "TEXT", nullable: true),
                    Chamber4Kind = table.Column<string>(type: "TEXT", nullable: true),
                    Chamber5Kind = table.Column<string>(type: "TEXT", nullable: true),
                    Chamber6Kind = table.Column<string>(type: "TEXT", nullable: true),
                    BodValue = table.Column<string>(type: "TEXT", nullable: true),
                    RecircEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    RawPumpEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    OutPumpEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    IsDeleted = table.Column<bool>(type: "INTEGER", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    SupersededById = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JokasoModelMaster", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ClientMaster",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ClientName = table.Column<string>(type: "TEXT", nullable: false),
                    Area = table.Column<string>(type: "TEXT", nullable: false),
                    Address = table.Column<string>(type: "TEXT", nullable: false),
                    Phone = table.Column<string>(type: "TEXT", nullable: true),
                    ContractorId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClientMaster", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClientMaster_ContractorMaster_ContractorId",
                        column: x => x.ContractorId,
                        principalTable: "ContractorMaster",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "JokasoMasters",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ManagementNo = table.Column<int>(type: "INTEGER", nullable: false),
                    ClientName = table.Column<string>(type: "TEXT", nullable: false),
                    Area = table.Column<string>(type: "TEXT", nullable: false),
                    Address = table.Column<string>(type: "TEXT", nullable: false),
                    Maker = table.Column<string>(type: "TEXT", nullable: false),
                    ModelName = table.Column<string>(type: "TEXT", nullable: false),
                    Capacity = table.Column<int>(type: "INTEGER", nullable: false),
                    ProcessingVolume = table.Column<decimal>(type: "TEXT", nullable: true),
                    CurrentBlowerModel = table.Column<string>(type: "TEXT", nullable: true),
                    TreatmentType = table.Column<int>(type: "INTEGER", nullable: false),
                    ContractType = table.Column<int>(type: "INTEGER", nullable: false),
                    Contractor = table.Column<int>(type: "INTEGER", nullable: false),
                    ClientMasterId = table.Column<int>(type: "INTEGER", nullable: true),
                    JokasoModelMasterId = table.Column<int>(type: "INTEGER", nullable: true),
                    ContractorMasterId = table.Column<int>(type: "INTEGER", nullable: true),
                    SubcontractorId = table.Column<int>(type: "INTEGER", nullable: true),
                    AssignedInspector = table.Column<string>(type: "TEXT", nullable: false),
                    LastContractYear = table.Column<int>(type: "INTEGER", nullable: true),
                    CleaningSealDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CleaningMemo = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JokasoMasters", x => x.Id);
                    table.ForeignKey(
                        name: "FK_JokasoMasters_ClientMaster_ClientMasterId",
                        column: x => x.ClientMasterId,
                        principalTable: "ClientMaster",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_JokasoMasters_ContractorMaster_ContractorMasterId",
                        column: x => x.ContractorMasterId,
                        principalTable: "ContractorMaster",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_JokasoMasters_ContractorMaster_SubcontractorId",
                        column: x => x.SubcontractorId,
                        principalTable: "ContractorMaster",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_JokasoMasters_JokasoModelMaster_JokasoModelMasterId",
                        column: x => x.JokasoModelMasterId,
                        principalTable: "JokasoModelMaster",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "BlowerCases",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    JokasoMasterId = table.Column<int>(type: "INTEGER", nullable: false),
                    InspectionRecordId = table.Column<int>(type: "INTEGER", nullable: true),
                    ReportedDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                    BlowerModel = table.Column<string>(type: "TEXT", nullable: false),
                    Resolution = table.Column<string>(type: "TEXT", nullable: true),
                    PartsStatus = table.Column<string>(type: "TEXT", nullable: true),
                    OrderRequestedDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    OrderedDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ContactRequestedDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ContactedDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    RepairedDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    InstalledDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    AmountYen = table.Column<int>(type: "INTEGER", nullable: true),
                    EstimateYen = table.Column<int>(type: "INTEGER", nullable: true),
                    ApprovalRequestedDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ApprovedDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ApprovedBy = table.Column<string>(type: "TEXT", nullable: true),
                    BilledDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ResolutionDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ResolutionBy = table.Column<string>(type: "TEXT", nullable: true),
                    RepairedBy = table.Column<string>(type: "TEXT", nullable: true),
                    InstalledBy = table.Column<string>(type: "TEXT", nullable: true),
                    BilledBy = table.Column<string>(type: "TEXT", nullable: true),
                    LastActionBy = table.Column<string>(type: "TEXT", nullable: true),
                    Memo = table.Column<string>(type: "TEXT", nullable: true),
                    IsCancelled = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BlowerCases", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BlowerCases_JokasoMasters_JokasoMasterId",
                        column: x => x.JokasoMasterId,
                        principalTable: "JokasoMasters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BlowerMaintenances",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    InspectionRecordId = table.Column<int>(type: "INTEGER", nullable: false),
                    ElementStatus = table.Column<string>(type: "TEXT", nullable: true),
                    OilStatus = table.Column<string>(type: "TEXT", nullable: true),
                    PartsStatus = table.Column<string>(type: "TEXT", nullable: true),
                    Remarks = table.Column<string>(type: "TEXT", nullable: true),
                    JokasoMasterId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BlowerMaintenances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BlowerMaintenances_JokasoMasters_JokasoMasterId",
                        column: x => x.JokasoMasterId,
                        principalTable: "JokasoMasters",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ClientRequests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    ClientName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Address = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Phone = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    ModelText = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Note = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    Latitude = table.Column<double>(type: "REAL", nullable: true),
                    Longitude = table.Column<double>(type: "REAL", nullable: true),
                    JokasoMasterId = table.Column<int>(type: "INTEGER", nullable: true),
                    RequestedBy = table.Column<string>(type: "TEXT", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    HandledBy = table.Column<string>(type: "TEXT", nullable: true),
                    HandledAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Reply = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClientRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClientRequests_JokasoMasters_JokasoMasterId",
                        column: x => x.JokasoMasterId,
                        principalTable: "JokasoMasters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "InspectionRecords",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    JokasoMasterId = table.Column<int>(type: "INTEGER", nullable: false),
                    JokasoModelMasterId = table.Column<int>(type: "INTEGER", nullable: true),
                    Capacity = table.Column<int>(type: "INTEGER", nullable: true),
                    ProcessingVolume = table.Column<decimal>(type: "TEXT", nullable: true),
                    TargetYear = table.Column<int>(type: "INTEGER", nullable: false),
                    TargetMonth = table.Column<int>(type: "INTEGER", nullable: false),
                    InspectionDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                    InspectorName = table.Column<string>(type: "TEXT", nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    StartedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    SaveVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    LastSaveToken = table.Column<string>(type: "TEXT", nullable: true),
                    LastSavedBy = table.Column<string>(type: "TEXT", nullable: true),
                    CleaningFollowUp = table.Column<string>(type: "TEXT", nullable: true),
                    CleaningSealSeen = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CleaningCount = table.Column<int>(type: "INTEGER", nullable: false),
                    CleaningFirstDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CleaningPrevDate = table.Column<DateTime>(type: "TEXT", nullable: true),
                    An1_Appearance = table.Column<string>(type: "TEXT", nullable: true),
                    An1_Odor = table.Column<string>(type: "TEXT", nullable: true),
                    An1_Clarity = table.Column<string>(type: "TEXT", nullable: true),
                    An1_Temp = table.Column<string>(type: "TEXT", nullable: true),
                    An1_pH = table.Column<string>(type: "TEXT", nullable: true),
                    An1_DO = table.Column<double>(type: "REAL", nullable: true),
                    An2_Appearance = table.Column<string>(type: "TEXT", nullable: true),
                    An2_Odor = table.Column<string>(type: "TEXT", nullable: true),
                    An2_Clarity = table.Column<string>(type: "TEXT", nullable: true),
                    An2_Temp = table.Column<string>(type: "TEXT", nullable: true),
                    An2_pH = table.Column<string>(type: "TEXT", nullable: true),
                    An2_DO = table.Column<double>(type: "REAL", nullable: true),
                    Aero_Appearance = table.Column<string>(type: "TEXT", nullable: true),
                    Aero_Odor = table.Column<string>(type: "TEXT", nullable: true),
                    Aero_Clarity = table.Column<string>(type: "TEXT", nullable: true),
                    Aero_Temp = table.Column<string>(type: "TEXT", nullable: true),
                    Aero_pH = table.Column<string>(type: "TEXT", nullable: true),
                    Aero_DO = table.Column<double>(type: "REAL", nullable: true),
                    Sed_Appearance = table.Column<string>(type: "TEXT", nullable: true),
                    Sed_Odor = table.Column<string>(type: "TEXT", nullable: true),
                    Sed_Clarity = table.Column<string>(type: "TEXT", nullable: true),
                    Sed_Temp = table.Column<string>(type: "TEXT", nullable: true),
                    Sed_pH = table.Column<string>(type: "TEXT", nullable: true),
                    Sed_DO = table.Column<double>(type: "REAL", nullable: true),
                    Ch5_Appearance = table.Column<string>(type: "TEXT", nullable: true),
                    Ch5_Odor = table.Column<string>(type: "TEXT", nullable: true),
                    Ch5_Clarity = table.Column<string>(type: "TEXT", nullable: true),
                    Ch5_Temp = table.Column<string>(type: "TEXT", nullable: true),
                    Ch5_pH = table.Column<string>(type: "TEXT", nullable: true),
                    Ch5_DO = table.Column<double>(type: "REAL", nullable: true),
                    Ch6_Appearance = table.Column<string>(type: "TEXT", nullable: true),
                    Ch6_Odor = table.Column<string>(type: "TEXT", nullable: true),
                    Ch6_Clarity = table.Column<string>(type: "TEXT", nullable: true),
                    Ch6_Temp = table.Column<string>(type: "TEXT", nullable: true),
                    Ch6_pH = table.Column<string>(type: "TEXT", nullable: true),
                    Ch6_DO = table.Column<double>(type: "REAL", nullable: true),
                    Dis_Appearance = table.Column<string>(type: "TEXT", nullable: true),
                    Dis_Clarity = table.Column<string>(type: "TEXT", nullable: true),
                    Dis_Temp = table.Column<string>(type: "TEXT", nullable: true),
                    Dis_Cl = table.Column<double>(type: "REAL", nullable: true),
                    Dis_ChemicalAmount = table.Column<string>(type: "TEXT", nullable: true),
                    An1_Scum = table.Column<string>(type: "TEXT", nullable: true),
                    An1_Sludge = table.Column<string>(type: "TEXT", nullable: true),
                    An1_Cleaning = table.Column<string>(type: "TEXT", nullable: true),
                    An2_Scum = table.Column<string>(type: "TEXT", nullable: true),
                    An2_Sludge = table.Column<string>(type: "TEXT", nullable: true),
                    An2_Cleaning = table.Column<string>(type: "TEXT", nullable: true),
                    Aero_Filter = table.Column<string>(type: "TEXT", nullable: true),
                    Aero_Outflow = table.Column<string>(type: "TEXT", nullable: true),
                    Aero_Transfer = table.Column<string>(type: "TEXT", nullable: true),
                    Aero_TransferRate = table.Column<string>(type: "TEXT", nullable: true),
                    Aero_Status = table.Column<string>(type: "TEXT", nullable: true),
                    Aero_Meter = table.Column<string>(type: "TEXT", nullable: true),
                    Aero_SedSludge = table.Column<string>(type: "TEXT", nullable: true),
                    Aero_ScumReturn = table.Column<string>(type: "TEXT", nullable: true),
                    Sed_Sludge = table.Column<string>(type: "TEXT", nullable: true),
                    Sed_Return = table.Column<string>(type: "TEXT", nullable: true),
                    Sed_Level = table.Column<string>(type: "TEXT", nullable: true),
                    Sed_BwCount = table.Column<string>(type: "TEXT", nullable: true),
                    Sed_BwMinutes = table.Column<string>(type: "TEXT", nullable: true),
                    Ch4_Filter = table.Column<string>(type: "TEXT", nullable: true),
                    Ch4_Transfer = table.Column<string>(type: "TEXT", nullable: true),
                    Ch4_TransferRate = table.Column<string>(type: "TEXT", nullable: true),
                    Ch4_Status = table.Column<string>(type: "TEXT", nullable: true),
                    Ch4_Meter = table.Column<string>(type: "TEXT", nullable: true),
                    Ch5_Scum = table.Column<string>(type: "TEXT", nullable: true),
                    Ch5_Sludge = table.Column<string>(type: "TEXT", nullable: true),
                    Ch5_Cleaning = table.Column<string>(type: "TEXT", nullable: true),
                    Ch6_Scum = table.Column<string>(type: "TEXT", nullable: true),
                    Ch6_Sludge = table.Column<string>(type: "TEXT", nullable: true),
                    Ch6_Cleaning = table.Column<string>(type: "TEXT", nullable: true),
                    Ch5_ScumReturn = table.Column<string>(type: "TEXT", nullable: true),
                    Ch6_ScumReturn = table.Column<string>(type: "TEXT", nullable: true),
                    Dis_Chemical = table.Column<string>(type: "TEXT", nullable: true),
                    Dis_Sludge = table.Column<string>(type: "TEXT", nullable: true),
                    Dis_Pipe = table.Column<string>(type: "TEXT", nullable: true),
                    Blower_Element = table.Column<string>(type: "TEXT", nullable: true),
                    Blower_PartsName = table.Column<string>(type: "TEXT", nullable: true),
                    Blower_Parts = table.Column<string>(type: "TEXT", nullable: true),
                    Blower_Oil = table.Column<string>(type: "TEXT", nullable: true),
                    Recirc_Transfer = table.Column<string>(type: "TEXT", nullable: true),
                    Recirc_TransferRate = table.Column<string>(type: "TEXT", nullable: true),
                    Recirc_Meter = table.Column<string>(type: "TEXT", nullable: true),
                    Pump_RawStatus = table.Column<string>(type: "TEXT", nullable: true),
                    Pump_RawFloat = table.Column<string>(type: "TEXT", nullable: true),
                    Pump_OutStatus = table.Column<string>(type: "TEXT", nullable: true),
                    Pump_OutFloat = table.Column<string>(type: "TEXT", nullable: true),
                    OverallStatus = table.Column<string>(type: "TEXT", nullable: false),
                    Remarks = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InspectionRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InspectionRecords_JokasoMasters_JokasoMasterId",
                        column: x => x.JokasoMasterId,
                        principalTable: "JokasoMasters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_InspectionRecords_JokasoModelMaster_JokasoModelMasterId",
                        column: x => x.JokasoModelMasterId,
                        principalTable: "JokasoModelMaster",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BlowerCasePhotos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    BlowerCaseId = table.Column<int>(type: "INTEGER", nullable: false),
                    Group = table.Column<string>(type: "TEXT", nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    Caption = table.Column<string>(type: "TEXT", nullable: false),
                    FileName = table.Column<string>(type: "TEXT", nullable: false),
                    Width = table.Column<int>(type: "INTEGER", nullable: false),
                    Height = table.Column<int>(type: "INTEGER", nullable: false),
                    UploadedBy = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BlowerCasePhotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BlowerCasePhotos_BlowerCases_BlowerCaseId",
                        column: x => x.BlowerCaseId,
                        principalTable: "BlowerCases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ClientRequestPhotos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ClientRequestId = table.Column<int>(type: "INTEGER", nullable: false),
                    FileName = table.Column<string>(type: "TEXT", nullable: false),
                    Width = table.Column<int>(type: "INTEGER", nullable: false),
                    Height = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClientRequestPhotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClientRequestPhotos_ClientRequests_ClientRequestId",
                        column: x => x.ClientRequestId,
                        principalTable: "ClientRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "BlowerModelOptions",
                columns: new[] { "Id", "IsActive", "Name", "SortOrder" },
                values: new object[,]
                {
                    { 1, true, "高槻CP-80", 1 },
                    { 2, true, "高槻CP-60", 2 },
                    { 3, true, "高槻HP-80", 3 },
                    { 4, true, "安永AP-80", 4 },
                    { 5, true, "安永AP-80F", 5 },
                    { 6, true, "安永LP-80", 6 },
                    { 7, true, "安永EP-80", 7 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_AppUsers_Username",
                table: "AppUsers",
                column: "Username",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_At",
                table: "AuditLogs",
                column: "At");

            migrationBuilder.CreateIndex(
                name: "IX_BlowerCasePhotos_BlowerCaseId",
                table: "BlowerCasePhotos",
                column: "BlowerCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_BlowerCases_JokasoMasterId",
                table: "BlowerCases",
                column: "JokasoMasterId");

            migrationBuilder.CreateIndex(
                name: "IX_BlowerMaintenances_JokasoMasterId",
                table: "BlowerMaintenances",
                column: "JokasoMasterId");

            migrationBuilder.CreateIndex(
                name: "IX_ClientMaster_ContractorId",
                table: "ClientMaster",
                column: "ContractorId");

            migrationBuilder.CreateIndex(
                name: "IX_ClientRequestPhotos_ClientRequestId",
                table: "ClientRequestPhotos",
                column: "ClientRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_ClientRequests_JokasoMasterId",
                table: "ClientRequests",
                column: "JokasoMasterId");

            migrationBuilder.CreateIndex(
                name: "IX_ClientRequests_Status",
                table: "ClientRequests",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_InspectionRecords_InspectionDate",
                table: "InspectionRecords",
                column: "InspectionDate");

            migrationBuilder.CreateIndex(
                name: "IX_InspectionRecords_JokasoMasterId",
                table: "InspectionRecords",
                column: "JokasoMasterId");

            migrationBuilder.CreateIndex(
                name: "IX_InspectionRecords_JokasoModelMasterId",
                table: "InspectionRecords",
                column: "JokasoModelMasterId");

            migrationBuilder.CreateIndex(
                name: "IX_JokasoMasters_ClientMasterId",
                table: "JokasoMasters",
                column: "ClientMasterId");

            migrationBuilder.CreateIndex(
                name: "IX_JokasoMasters_Contractor_ManagementNo",
                table: "JokasoMasters",
                columns: new[] { "Contractor", "ManagementNo" });

            migrationBuilder.CreateIndex(
                name: "IX_JokasoMasters_ContractorMasterId",
                table: "JokasoMasters",
                column: "ContractorMasterId");

            migrationBuilder.CreateIndex(
                name: "IX_JokasoMasters_JokasoModelMasterId",
                table: "JokasoMasters",
                column: "JokasoModelMasterId");

            migrationBuilder.CreateIndex(
                name: "IX_JokasoMasters_SubcontractorId",
                table: "JokasoMasters",
                column: "SubcontractorId");

            migrationBuilder.CreateIndex(
                name: "IX_JokasoModelMaster_Maker_ModelName",
                table: "JokasoModelMaster",
                columns: new[] { "Maker", "ModelName" },
                unique: true,
                filter: "\"IsDeleted\" = 0 AND \"SupersededById\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppUsers");

            migrationBuilder.DropTable(
                name: "AuditLogs");

            migrationBuilder.DropTable(
                name: "BlowerCasePhotos");

            migrationBuilder.DropTable(
                name: "BlowerMaintenances");

            migrationBuilder.DropTable(
                name: "BlowerModelOptions");

            migrationBuilder.DropTable(
                name: "ClientRequestPhotos");

            migrationBuilder.DropTable(
                name: "InspectionRecords");

            migrationBuilder.DropTable(
                name: "BlowerCases");

            migrationBuilder.DropTable(
                name: "ClientRequests");

            migrationBuilder.DropTable(
                name: "JokasoMasters");

            migrationBuilder.DropTable(
                name: "ClientMaster");

            migrationBuilder.DropTable(
                name: "JokasoModelMaster");

            migrationBuilder.DropTable(
                name: "ContractorMaster");
        }
    }
}
