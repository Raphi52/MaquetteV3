using System.Globalization;
using System.Reflection;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using static RigV3.Serveur.Socle.Editions.DonneesEdition;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES D'UNE EDITION QUE LA V3 COMPOSE ELLE-MEME (SED-001, lot 1 du plan-78e3a1ea). RIG v2 fabrique le flux d'une edition FUSION_RIG
/// par son moteur C++ (RIG.MOTEURCPP.MoteurCPP.GenererFichierDonneesLot2, appele par Extraction\PlugIn_E_FUSION_RIG.Extraire, :16-40) : un
/// DOCUMENT de libelle le processus, des ETAPE, des OPERATION et leurs ULT (LIBELLE, VALEUR), lu par la fusion. La V3 n'a pas ce moteur :
/// chaque ENTITE SOURCE (DMNED_CODE_ENTITE_SOURCE) a son extracteur, une classe de ce serveur qui implemente <see cref="IExtracteurEdition"/>,
/// TROUVEE SEULE au premier appel comme les modules (aucune liste a completer). Un lot qui produit des documents d'une autre entite ajoute la
/// sienne (docs\reconstruction\editions-moteur.md). Le moteur ajoute a chaque flux compose l'etape commune « Info general sur la demande »
/// (<see cref="InfoGeneral"/>), que les pieds de page des maquettes lisent.
/// </summary>
internal interface IExtracteurEdition
{
    /// <summary>L'entite source que l'extracteur sait lire (« PROC_COLL »), comme RIG v2 l'ecrit dans DMNED_CODE_ENTITE_SOURCE.</summary>
    string EntiteSource { get; }

    /// <summary>Les etapes du flux de l'entite <paramref name="idSource"/> (DMNED_VALEUR_ID_SOURCE) ; null et le motif si elle n'est pas
    /// dans la base du greffe. Une lecture seule.</summary>
    Task<(IReadOnlyList<XElement>? Etapes, string? Motif)> ExtraireAsync(SqlConnection cn, SqlTransaction? tx, string idSource, CancellationToken ct);
}

internal static class ExtracteursEdition
{
    private static readonly Lazy<IReadOnlyDictionary<string, IExtracteurEdition>> Tous = new(() =>
        typeof(ExtracteursEdition).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IExtracteurEdition).IsAssignableFrom(t)
                        && t.GetConstructor(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, Type.EmptyTypes) is not null)
            .Select(t => (IExtracteurEdition)Activator.CreateInstance(t, nonPublic: true)!)
            .ToDictionary(e => e.EntiteSource, StringComparer.OrdinalIgnoreCase));

    /// <summary>L'extracteur de l'entite <paramref name="entite"/> ; null si la V3 n'en a pas.</summary>
    internal static IExtracteurEdition? De(string? entite)
        => string.IsNullOrWhiteSpace(entite) ? null : Tous.Value.GetValueOrDefault(entite.Trim());

    /// <summary>Les entites sources que la V3 sait lire (pour le motif d'un refus).</summary>
    internal static IEnumerable<string> Entites => Tous.Value.Keys.OrderBy(k => k, StringComparer.Ordinal);

    /// <summary>
    /// L'etape « Info general sur la demande » (le flux de RIG v2 du certificat LOT2_CERT_FAILLITE de RIG_DEV, 03/12/2026, en donne les ULT) :
    /// la demande, l'agent, la date et les coordonnees du greffe de PARAM_EDITIONS (Adresse1 = PRMED_ADRESSE_ENTETE1, Adresse2 =
    /// PRMED_ADRESSE_ENTETE2 -- la ligne des pieds de page --, Telephone, Telecopie, Adresse Tribunal).
    /// </summary>
    internal static XElement InfoGeneral(IReadOnlyDictionary<string, string?> parametres, IReadOnlyDictionary<string, string> greffe, string codeGreffe,
                                         string? numeroDemande, string nomAgent, DateTime maintenant)
    {
        string P(string c) => parametres.GetValueOrDefault(c) ?? "";
        var morceaux = nomAgent.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var initiales = string.Concat(morceaux.Select(m => char.ToUpperInvariant(m[0])));
        return Etape("Info general sur la demande", Operation("Info general sur la demande",
            ("Numero Demande", numeroDemande), ("Nom Utilisateur", morceaux.ElementAtOrDefault(1) ?? nomAgent),
            ("Prenom Utilisateur", morceaux.Length > 1 ? morceaux[0] : ""), ("Initiales Utilisateur", initiales), ("Code Greffe", codeGreffe),
            ("Date du jour", Date(maintenant)), ("Nom du greffe", greffe.GetValueOrDefault("TypeGTC")), ("Date en Clair", DateEnClair(maintenant)),
            ("Ville du greffe", P("PRMED_VILLE_MAJ")), ("Adresse1", P("PRMED_ADRESSE_ENTETE1")), ("Adresse2", P("PRMED_ADRESSE_ENTETE2")),
            ("Telephone", P("PRMED_TELEPHONE")), ("Telecopie", P("PRMED_TELECOPIE")), ("Adresse Tribunal", Multiligne(P("PRMED_ADRESSE_TRIBUNAL"))),
            ("Pied de page", P("PRMED_ADRESSE_ENTETE2"))));
    }
}

/// <summary>
/// L'entite PROC_COLL, une PROCEDURE COLLECTIVE (DMNED_VALEUR_ID_SOURCE = PRCLL_ID_PRCLL) : l'etape « Affichage PC » du flux EDIT_PC de RIG v2,
/// ses operations « Infos PC », « Entreprise de la PC » et « Infos Dossier RCS », avec les ULT que lisent les maquettes des certificats
/// (3801_CERT_FAILLITE, 3801_CERTNONPC...) sous les libelles et formats du flux de RIG v2 (LOT2_CERT_FAILLITE de RIG_DEV, PC 18838 :
/// dates « 26/03/2013 », SIREN « 403 419 807 », libelles des codes de solution, de cloture et de type de PC dans leur forme d'edition
/// SIMPLIFIE_EDIT, « N° de Gestion : 1996B00025 »). Le dossier RCS et l'entreprise sont ceux de la V3 (rcs.Dossier, rcs.Identite).
/// ECART NOMME : RIG v2 met aussi l'etablissement, le dirigeant, les organes, les instances, les evenements de procedure ; la V3 ne les
/// compose pas encore -- une maquette qui les lit les a vides.
/// </summary>
internal sealed class ExtracteurProcedureCollective : IExtracteurEdition
{
    public string EntiteSource => "PROC_COLL";

    public async Task<(IReadOnlyList<XElement>? Etapes, string? Motif)> ExtraireAsync(SqlConnection cn, SqlTransaction? tx, string idSource, CancellationToken ct)
    {
        if (!int.TryParse(idSource.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return (null, $"La procédure collective « {idSource} » n'est pas un identifiant de la base (PRCLL_ID_PRCLL).");
        await using var cmd = new SqlCommand("""
            SELECT p.Id AS PRCLL_ID_PRCLL, p.NumeroProcedure AS PRCLL_NUM_PC, p.NomAffaire AS PRCLL_NOM_AFFAIRE, p.DateOuverture AS PRCLL_DATE_OUVERTURE, p.DateSauvegarde AS PRCLL_DATE_SAUVEGARDE, p.DateSolution AS PRCLL_DATE_SOLUTION,
                   p.DateCloture AS PRCLL_DATE_CLOTURE, p.Solution AS PRCLL_CODE_SOLUTION, s.LibelleEdition AS R_CODESOLUTI_SIMPLIFIE_EDIT, c.LibelleEdition AS R_CODECLOTUR_SIMPLIFIE_EDIT,
                   t.LibelleEdition AS R_TYPEPC_SIMPLIFIE_EDIT, p.EstInscriteMetiers AS PRCLL_INSCRIT_REGISTRE_METIER, p.NumeroMetiers AS PRCLL_NUM_RM, p.DateCessationPaiements AS PRCLL_DATE_CESS_PAIEMENT, p.DateActe AS PRCLL_DATE_ACTE,
                   p.NomDebiteurPrincipal AS PRCLL_NOM_DEBITEUR_PRINCIPAL, d.Id, d.NumeroGestion, d.DateImmatriculation, d.DateRadiation,
                   e.Id, e.SirenDeclare, e.Denomination, e.FormeJuridique, e.Sigle, e.CodeNaf
            FROM pcol.ProcedureCollective AS p
            LEFT JOIN pcol.Solution AS s ON s.Code = p.Solution
            LEFT JOIN pcol.MotifCloture AS c ON c.Code = p.MotifCloture
            LEFT JOIN pcol.TypeProcedure AS t ON t.Code = CONVERT(varchar(10), p.TypeProcedure)
            LEFT JOIN rcs.Dossier AS d ON d.Id = p.IdDossier AND d.Genre = N'Rcs'
            LEFT JOIN rcs.Identite AS e ON e.Id = d.IdIdentite
            WHERE p.Id = @id
            """, cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return (null, $"La procédure collective {id} n'est pas dans la base du greffe.");
        string S(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!.Trim();
        string D(int i) => r.IsDBNull(i) ? "" : Date(r.GetDateTime(i));
        var inscritRm = !r.IsDBNull(11) && Convert.ToBoolean(r.GetValue(11), CultureInfo.InvariantCulture);
        var siren = Siren(S(21));
        var numeroGestion = S(17);
        var infosPc = Operation("Infos PC",
            ("ID procedure_collective", S(0)), ("Num PC", S(1)), ("Date Acte", D(14)), ("Date Cess Paiement", D(13)), ("Date Sauvegarde", D(4)),
            ("Date Cloture", D(6)), ("Date Ouverture", D(3)), ("Date Solution", D(5)),
            ("Date Solution Clair", r.IsDBNull(5) ? "" : DateEnClair(r.GetDateTime(5))), ("Nom Affaire", S(2)), ("Lib Code Cloture", S(9)),
            ("Lib Type PC", S(10)), ("Lib Code Solution", S(8)), ("Inscrit RM", inscritRm ? "1" : "0"), ("Num RM", inscritRm ? S(12) : ""),
            ("CodeSolution", S(7)), ("Nom debiteur principal", S(15).Length > 0 ? S(15) : S(2)));
        var entreprise = Operation("Entreprise de la PC",
            ("Id entreprise", S(20)), ("Designation Entreprise", S(22)), ("Forme juridique réduite", S(23)), ("Siren", siren), ("Sigle", S(24)),
            ("Code NAF", S(25)));
        var dossier = Operation("Infos Dossier RCS",
            ("ID_DSRCS : ID dossier RCS", S(16)), ("NumGestion", numeroGestion),
            ("n° gestion", numeroGestion.Length > 0 ? "N° de Gestion : " + numeroGestion : ""), ("Inscrit RM", inscritRm ? "1" : "0"),
            ("RCSRM Siren", siren.Length > 0 ? "RCS " + siren : ""), ("date d'immatriculation", D(18)), ("date de radiation", D(19)));
        return ([Etape("Affichage PC", infosPc, entreprise, dossier)], null);
    }
}
