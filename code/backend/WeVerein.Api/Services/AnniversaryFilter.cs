using System.Linq.Expressions;
using System.Text.Json;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Liest und prüft die Jubiläumsstufen-Konfiguration einer Organisation und zerlegt die gespeicherten Stufenlisten.</summary>
internal static class AnniversaryFilter
{
    /// <summary>Grenzt die zulässigen Jubiläumsstufen ab.</summary>
    public const int MinStage = 1;
    public const int MaxAgeStage = 150;
    public const int MaxMembershipStage = 100;

    /// <summary>Prüft, ob eine Stufenliste nicht leer, aufsteigend, eindeutig und im zulässigen Bereich ist.</summary>
    public static bool IsValidStages(IReadOnlyList<int>? stages, int maximum)
    {
        if (stages is null || stages.Count == 0) return false;
        var previous = 0;
        foreach (var stage in stages)
        {
            if (stage < MinStage || stage > maximum || stage <= previous) return false;
            previous = stage;
        }
        return true;
    }

    /// <summary>Zerlegt eine gespeicherte JSON-Liste in Jubiläumsstufen; ungültige Inhalte liefern eine leere Liste.</summary>
    public static IReadOnlyList<int> ParseStages(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return [];
        try { return JsonSerializer.Deserialize<List<int>>(stored) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>Serialisiert geprüfte Jubiläumsstufen als JSON-Liste für die Speicherung.</summary>
    public static string SerializeStages(IReadOnlyList<int> stages) => JsonSerializer.Serialize(stages);

    /// <summary>Liefert die gespeicherte oder die Standardkonfiguration einer Organisation.</summary>
    public static async Task<AnniversaryStages> ReadAsync(
        WeVereinDbContext db, Guid organizationId, CancellationToken cancellationToken) =>
        await db.AnniversaryStages.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId, cancellationToken)
        ?? new AnniversaryStages { OrganizationId = organizationId };

    /// <summary>Prüft die Auswahlwerte des Jubilarenfilters.</summary>
    public static bool IsValidBasis(string? basis) =>
        basis is null or "" or "Birthday" or "Membership" or "Both";

    /// <summary>Prüft, ob das Jahr ein zulässiges Kalenderjahr darstellt.</summary>
    public static bool IsValidYear(int year) => year is >= 1900 and <= 2200;

    /// <summary>Prüft die Wahl des Jubiläumsjahres und der Basisart in einer Anfrage.</summary>
    public static bool IsValidSelection(int? year, string? basis) =>
        (year is null || IsValidYear(year.Value)) && IsValidBasis(basis) && (year is not null || string.IsNullOrEmpty(basis));

    /// <summary>Wendet den Jubilarenfilter serverseitig an; eine ausgeschaltete Basisart liefert keine Treffer.</summary>
    public static IQueryable<Member> Apply(
        IQueryable<Member> members, AnniversaryStages stages, int year, string? basis)
    {
        var effective = string.IsNullOrEmpty(basis) ? "Both" : basis;
        var birthdayActive = stages.AgeEnabled && effective is "Birthday" or "Both";
        var membershipActive = stages.MembershipYearsEnabled && effective is "Membership" or "Both";
        // Vollendete Jahre: Alter im Jahr = Jahrespende minus Geburtsjahr; Mitgliedsjahre = Jahrespende minus Eintrittsjahr.
        return ApplyStages(members, stages, year, birthdayActive, membershipActive);
    }

    /// <summary>Filtert die Mitglieder nach Jahr, Basisart und vollendeten Jahren anhand der gespeicherten Stufenlisten.</summary>
    private static IQueryable<Member> ApplyStages(
        IQueryable<Member> members, AnniversaryStages stages, int year, bool birthdayActive, bool membershipActive)
    {
        var birthdayStages = ParseStages(stages.AgeStages).ToList();
        var membershipStages = ParseStages(stages.MembershipYearStages).ToList();
        Expression<Func<Member, bool>> matchBirthday = member => member.MemberType == "Person" &&
            member.BirthDate != null &&
            year - member.BirthDate.Value.Year >= 0 &&
            birthdayStages.Contains(year - member.BirthDate.Value.Year);
        Expression<Func<Member, bool>> matchMembership = member => member.EntryDate != null &&
            year - member.EntryDate.Value.Year >= 0 &&
            membershipStages.Contains(year - member.EntryDate.Value.Year);

        if (birthdayActive && membershipActive)
            return members.Where(MatchAny(matchBirthday, matchMembership));
        if (birthdayActive)
            return members.Where(matchBirthday);
        if (membershipActive)
            return members.Where(matchMembership);
        return members.Where(member => false);
    }

    /// <summary>Verknüpft zwei Bedingungen für Mitglieder per Oder.</summary>
    private static Expression<Func<Member, bool>> MatchAny(
        Expression<Func<Member, bool>> left, Expression<Func<Member, bool>> right)
    {
        var parameter = Expression.Parameter(typeof(Member), "member");
        var leftBody = new ReplaceParameterVisitor(left.Parameters[0], parameter).Visit(left.Body)!;
        var rightBody = new ReplaceParameterVisitor(right.Parameters[0], parameter).Visit(right.Body)!;
        return Expression.Lambda<Func<Member, bool>>(Expression.OrElse(leftBody, rightBody), parameter);
    }

    /// <summary>Ersetzt im Ausdrucksbaum einen Parameter durch einen anderen.</summary>
    private sealed class ReplaceParameterVisitor(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        /// <summary>Liefert den Zielparameter, sobald der Quellparameter angetroffen wird.</summary>
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
