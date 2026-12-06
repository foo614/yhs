using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;

namespace YSHeng.Api.Features;

public static class BankInvoiceSchema
{
    public static async Task EnsureAsync(WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (!db.Database.IsNpgsql()) return;
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "BankInvoices" (
                "Id" uuid PRIMARY KEY,
                "LoanId" uuid NOT NULL REFERENCES "LoanApplications" ("Id") ON DELETE RESTRICT,
                "VehicleId" uuid NOT NULL REFERENCES "Vehicles" ("Id") ON DELETE RESTRICT,
                "CustomerId" uuid NOT NULL REFERENCES "Customers" ("Id") ON DELETE RESTRICT,
                "PaymentRecordId" uuid NULL REFERENCES "PaymentRecords" ("Id") ON DELETE RESTRICT,
                "Version" integer NOT NULL,
                "InvoiceNumber" text NULL,
                "InvoiceDate" date NOT NULL,
                "IssuerName" text NOT NULL,
                "IssuerAddress" text NULL,
                "BankName" text NOT NULL,
                "BankAddress" text NULL,
                "BankReference" text NULL,
                "BuyerName" text NOT NULL,
                "BuyerAddress" text NULL,
                "BuyerPhone" text NULL,
                "BuyerIdentityNumber" text NULL,
                "PlateNumber" text NOT NULL,
                "VehicleDescription" text NOT NULL,
                "VehicleYear" integer NULL,
                "ChassisNumber" text NULL,
                "EngineNumber" text NULL,
                "SalesPrice" numeric NOT NULL,
                "LoanAmount" numeric NOT NULL,
                "DepositAmount" numeric NOT NULL,
                "DownPaymentAmount" numeric NOT NULL,
                "DiscountAmount" numeric NOT NULL,
                "RegistrationFee" numeric NOT NULL,
                "InsuranceAmount" numeric NOT NULL,
                "InsuranceIncludedInPrice" boolean NOT NULL DEFAULT TRUE,
                "RoadTaxAmount" numeric NOT NULL,
                "RoadTaxIncludedInPrice" boolean NOT NULL DEFAULT TRUE,
                "OtherCharges" numeric NOT NULL,
                "Remarks" text NULL,
                "PostedDate" date NULL,
                "FollowUpDate" date NULL,
                "IssuedAt" timestamptz NULL,
                "IssuedPdf" bytea NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_BankInvoices_LoanId" ON "BankInvoices" ("LoanId");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_BankInvoices_InvoiceNumber" ON "BankInvoices" ("InvoiceNumber");
            """);
    }
}
