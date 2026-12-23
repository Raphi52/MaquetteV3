using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>Ce que la liasse REGENT décide : la demande à créer, son dossier et le type de liasse.</summary>
internal sealed record QualificationLiasse(string Processus, char Mouvement, int? Dossier, string? NumeroGestion, string Designation,
    string Liaison, string Anterieur, string TypeLiasse)
{
    /// <summary>LiasseCfeEdiV2._CreerDemandeArrivee : une immatriculation ne se relie pas à un dossier déjà vivant.</summary>
    public int? DossierDeLaDemande => Mouvement == 'I' ? null : Dossier;

    /// <summary>« A » (à qualifier) quand la liasse ne suffit pas à choisir le processus, sinon « Q » (qualifiée).</summary>
    public string EtatDemande => Processus is "IMMAT" or "MODIF" ? "A" : CreationV2.EtatQualifiee;

    public string NomDemande => Designation + (Liaison.StartsWith('H') || Liaison.StartsWith('J') ? " " + Liaison : "")
        + (Anterieur != "" ? " - corrige la liasse n° " + Anterieur : "");
}

/// <summary>
/// La liasse à la norme REGENT 2016 (lot 15 du plan-9ec7f16d) : quelle demande elle ouvre. RIG v2 ne se fie PAS au « typeFormalite » de
/// l'INPI (C, M ou R) mais au contenu : LiasseCfe2016.cs (EdiFluxGenerique), propriétés IMR, TypeRcs, FormeJuridique, OrigineFonds,
/// CodeProcessusImmat, CodeProcessusModif et TypeLiasse. Une formalité « R » devient ainsi une modification (cessation sans radiation),
/// une « M » une immatriculation secondaire ou par transfert (aucun dossier vivant dans ce greffe).
/// </summary>
internal static class InpiLiasses
{
    private static string Valeur(XElement? depart, params string[] chemin)
    {
        foreach (var pas in chemin) depart = depart?.Element(pas);
        return depart?.Value ?? "";
    }

    public static async Task<QualificationLiasse> QualifierAsync(GesteEnCours g, XElement regent, string codeGreffe, CancellationToken ct)
    {
        var liasse = regent.Element("ServiceApplicatif")?.Element("Liasse") ?? throw new InvalidDataException("Liasse absente.");
        var service = liasse.Element("Service") ?? throw new InvalidDataException("Service de la liasse absent.");
        var codes = service.Element("EDF")?.Elements("C10").Select(c => Valeur(c, "C10.1")).Where(c => c != "").ToList() ?? [];
        if (codes.Count == 0) throw new InvalidDataException("Aucun événement dans la liasse.");
        bool Evenement(string debut) => codes.Any(c => c.StartsWith(debut, StringComparison.Ordinal));
        var pp = codes.Any(c => c.Contains('P'));
        var pm = codes.Any(c => c.Contains('M') || c.Contains("38F", StringComparison.Ordinal));
        var morale = pm ? liasse.Element("PersonneMorale") : null;
        var physique = pp ? liasse.Element("PersonnePhysique") : null;
        var entreprise = liasse.Element("Entreprise");
        var etablissement = entreprise?.Element("Etablissement");
        var c05 = Valeur(service, "IDF", "C05");

        // DossierRcs : le dernier dossier vivant de ce SIREN, un agent commercial n'étant cherché que pour une liasse « R ».
        var dossier = await DossierAsync(g, Valeur(entreprise, "IPU", "U02"), c05 == "R", ct);
        var forme = await FormeAsync(g, morale, ct);

        // isSiegeRessort et AdresseSiegeCfe : l'adresse du siège (module SIU), dont la commune dit le greffe.
        var siege = entreprise?.Element("SIU")?.Element("U11");
        var siegeRessort = siege is not null && await CommuneDuRessortAsync(g, Valeur(siege, "U11.3"), codeGreffe, ct);

        var typeRcs = dossier?.TypeRcs ?? TypeRcs(c05, pp, forme, Evenement("01M"), Evenement("0") || siegeRessort || siege is null);
        var type2 = typeRcs?.EndsWith('2') == true;
        // #255 : la fermeture (80M, 40M) du dernier établissement d'un dossier secondaire le radie. Le nettoyage de la V2 retire l'événement 80
        // devant un 54 ou un 56.
        var dernier = dossier is not null && type2 && (Evenement("80M") && !Evenement("54") && !Evenement("56") || Evenement("40M"))
            && await EtablissementsVivantsAsync(g, dossier.Id, codeGreffe, ct) == 1;
        var radiation = dernier || new[] { "27P", "41P", "41M", "42M", "83P" }.Any(Evenement)
            || Evenement("28M") && dossier is not null && await EstDissousAsync(g, dossier.Id, ct);
        var mouvement = radiation ? 'R' : Evenement("0") || dossier is null ? 'I' : 'M';
        var transfert = Evenement("11");
        var processus = mouvement switch
        {
            'R' => dossier is null ? pp ? "RA1" : "RB1" : dossier.TypeRcs == "AC" ? "RADAC" : "R" + dossier.TypeRcs,
            'I' => await ImmatriculationAsync(g, typeRcs, transfert, Evenement("24"), etablissement, ct),
            _ => Modification(typeRcs, morale, forme, transfert && siegeRessort)
        };
        var designation = morale is not null ? Valeur(morale, "ICM", "M01", "M01.1")
            : physique is not null ? Valeur(physique, "ICP", "P01", "P01.3") + " " + Valeur(physique, "ICP", "P01", "P01.2") : "";
        if (designation == "" && dossier is not null) designation = await DesignationAsync(g, dossier.Id, ct);
        var anterieur = Valeur(service, "EDF", "C11");
        return new(processus, mouvement, dossier?.Id, dossier?.NumeroGestion, designation, Valeur(service, "IDF", "C02"),
            anterieur == "." ? "" : anterieur, TypeLiasse(typeRcs, mouvement, transfert, dernier, service, physique, c05, Evenement));
    }

    private sealed record DossierVivant(int Id, string TypeRcs, string NumeroGestion);

    // DossierRCS.GetDossierRCSLastByNumSiren, puis « si le dossier est radié, on l'ignore » : seul un dossier vivant compte.
    private static async Task<DossierVivant?> DossierAsync(GesteEnCours g, string siren, bool agentCommercial, CancellationToken ct)
    {
        if (siren == "") return null;
        await using var r = await g.LireAsync("""
            SELECT TOP (1) Id, RTRIM(TypeRcs), RTRIM(NumeroGestion) FROM rcs.Dossier
            WHERE Genre = 'Rcs' AND Siren = @s AND DateRadiation IS NULL AND CASE WHEN TypeRcs = 'AC' THEN 1 ELSE 0 END = @ac
            ORDER BY DateImmatriculation DESC, Id DESC
            """, ct, new SqlParameter("@s", siren), new SqlParameter("@ac", agentCommercial ? 1 : 0));
        return await r.ReadAsync(ct) ? new(r.GetInt32(0), r.GetString(1), r.GetString(2)) : null;
    }

    // LiasseCfe2016.FormeJuridique : la lettre du registre (B, C, D) de la forme qui porte ce code INSEE. De deux formes, la V2 préfère celle
    // dont le capital (fixe ou variable) est celui de la liasse ; dans RIG_DEV, cela ne départage jamais deux registres (lu le 23/12/2026 :
    // 6 codes INSEE partagés entre B et D, au même capital), et la première compte.
    private static async Task<string?> FormeAsync(GesteEnCours g, XElement? morale, CancellationToken ct)
    {
        var code = Valeur(morale, "FJM", "M21", "M21.1");
        if (code is "" or ".") return null;
        await using var r = await g.LireAsync("""
            SELECT TOP (1) RTRIM(FileNumeroGestion) FROM ref.FormeJuridique
            WHERE CHARINDEX(@separateur + @code + @separateur, @separateur + CodeNfeaiReception + @separateur) > 0 ORDER BY Code
            """, ct, new SqlParameter("@separateur", ";"), new SqlParameter("@code", code));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : null;
    }

    // COMMUNE.GetCOMMUNE(code INSEE) : la commune encore en vigueur d'abord ; son greffe comparé à INFO_GREFFE.CODE_GREFFE_POURADRESSE.
    private static async Task<bool> CommuneDuRessortAsync(GesteEnCours g, string insee, string codeGreffe, CancellationToken ct)
    {
        if (insee == "") return false;
        await using var r = await g.LireAsync("""
            SELECT TOP (1) CASE WHEN RTRIM(c.CodeGreffe) = ISNULL((SELECT TOP (1) RTRIM(i.CodeGreffePourAdresse) FROM ref.InformationGreffe i ORDER BY i.Id), @g)
                THEN 1 ELSE 0 END
            FROM ref.Commune c WHERE c.CodeInsee = @i ORDER BY c.EstPerime, c.CodePostal
            """, ct, new SqlParameter("@g", codeGreffe), new SqlParameter("@i", insee));
        return await r.ReadAsync(ct) && r.GetInt32(0) == 1;
    }

    // LiasseCfe2016.TypeRcs quand aucun dossier vivant n'est trouvé : la lettre par la nature de l'activité (C05), le chiffre par le siège.
    private static string? TypeRcs(string c05, bool pp, string? forme, bool immatMorale, bool principal)
    {
        var lettre = c05 switch
        {
            "R" => immatMorale ? "B" : "AC",
            "G" => forme is "B" or "C" or "D" ? forme : "C",
            "L" => "I",
            "C" or "M" or "A" or "X" or "Y" or "Z" => pp ? "A" : forme ?? "",
            _ => ""
        };
        return lettre is "" ? null : lettre == "AC" ? "AC" : lettre + (principal ? "1" : "2");
    }

    // DossierRCS.EtablissementsRessortVivants : ni supprimés, ni anciens, ni sièges, et du ressort.
    private static async Task<int> EtablissementsVivantsAsync(GesteEnCours g, int dossier, string codeGreffe, CancellationToken ct)
    {
        await using var r = await g.LireAsync("""
            SELECT COUNT(*) FROM v2.ETABLISSEMENT e JOIN ref.TypeAdresse t ON t.Code = e.ETBLS_TYPE_ADRESSE
            WHERE e.ETBLS_ID_DSRCS = @d AND e.ETBLS_SUPPRIME = 0 AND t.EstAncienEtablissement = 0
              AND e.ETBLS_TYPE_ADRESSE NOT IN ('HRM', 'SPM', 'NQS', 'HRP', 'XPP')
              AND (e.ETBLS_CODE_GREFFE IS NULL OR RTRIM(e.ETBLS_CODE_GREFFE) =
                   ISNULL((SELECT TOP (1) RTRIM(i.CodeGreffePourAdresse) FROM ref.InformationGreffe i ORDER BY i.Id), @g))
            """, ct, new SqlParameter("@d", dossier), new SqlParameter("@g", codeGreffe));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
    }

    private static async Task<bool> EstDissousAsync(GesteEnCours g, int dossier, CancellationToken ct)
    {
        await using var r = await g.LireAsync("SELECT TOP (1) 1 FROM v2.INSCRIT_PM WHERE INSPM_ID_DSRCS = @d AND INSPM_DATE_DISSOLUTION IS NOT NULL",
            ct, new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct);
    }

    private static async Task<string> DesignationAsync(GesteEnCours g, int dossier, CancellationToken ct)
    {
        await using var r = await g.LireAsync("""
            SELECT ISNULL((SELECT TOP (1) p.INSPM_DENOMINATION_USAGE FROM v2.INSCRIT_PM p WHERE p.INSPM_ID_DSRCS = d.Id),
                          LTRIM(RTRIM(CONCAT(RTRIM(i.Patronyme), ' ', RTRIM(i.Prenom)))))
            FROM rcs.Dossier d LEFT JOIN rcs.Identite i ON i.Id = d.IdIdentite WHERE d.Id = @d
            """, ct, new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0).Trim() : "";
    }

    private static async Task<string> ImmatriculationAsync(GesteEnCours g, string? type, bool transfert, bool entreeAuRcs, XElement? etablissement,
        CancellationToken ct)
    {
        if (type is null) return "IMMAT";
        if (type == "AC") return "IAC";
        if (type == "D1") return transfert ? "D1_T" : "D1";
        if (type is not ("A1" or "B1")) return type;
        // Une personne physique déjà au répertoire des métiers et qui entre au RCS (événement 24) n'est pas un transfert.
        var code = type + (transfert && (type == "B1" || !entreeAuRcs) ? "_T" : "_");
        return await OrigineAsync(g, etablissement, ct) switch
        {
            null => transfert ? code : code + "C",
            "A" or "AP" => code + "A",
            "LG" or "GM" or "FE" or "H" => code + "L",
            _ => code.EndsWith('_') ? code + "C" : code
        };
    }

    // LiasseCfe2016.OrigineFonds : le code (E21.1), la mutation annoncée (E22.1) et, pour « 9 - autre », le libellé (E21.2).
    private static async Task<string?> OrigineAsync(GesteEnCours g, XElement? etablissement, CancellationToken ct)
    {
        var origine = Valeur(etablissement, "ORE", "E21", "E21.1");
        if (origine == "") return null;
        if (Valeur(etablissement, "ORE", "E22", "E22.1") is not ("" or "."))
        {
            if (origine is "3" or "9") return "A";
            if (origine == "4") return "AP";
        }
        var libelle = Valeur(etablissement, "ORE", "E21", "E21.2").ToLower(CultureInfo.CurrentCulture);
        await using var r = await g.LireAsync("""
            SELECT RTRIM(R_ORIGINEFON_VALEUR), R_ORIGINEFON_VALEUR_NFEAI_RECEP FROM v2.ORIGINE_FONDS
            WHERE CHARINDEX(@separateur + @o + @separateur, @separateur + R_ORIGINEFON_VALEUR_NFEAI_RECEP + @separateur) > 0 ORDER BY R_ORIGINEFON_VALEUR
            """, ct, new SqlParameter("@separateur", ";"), new SqlParameter("@o", origine));
        while (await r.ReadAsync(ct))
            if (origine != "9" || libelle != "" && r.GetString(1).Split(';', StringSplitOptions.RemoveEmptyEntries)
                    .Any(m => !int.TryParse(m, out _) && libelle.Contains(m.ToLower(CultureInfo.CurrentCulture), StringComparison.Ordinal)))
                return r.GetString(0);
        return "C";
    }

    // CodeProcessusModif : une forme juridique d'un autre registre (B vers D) et un siège secondaire devenu principal changent le type.
    private static string Modification(string? type, XElement? morale, string? forme, bool siegeEntrant)
    {
        if (type is null) return "MODIF";
        var (lettre, chiffre) = (type[..^1], type[^1..]);
        var ancienne = Valeur(morale, "AIM", "M12");
        var nouvelleLettre = lettre is "B" or "D" && ancienne != "" && ancienne != Valeur(morale, "FJM", "M21", "M21.1")
            && forme is { Length: > 0 } l && l != lettre ? l : "";
        var nouveauChiffre = chiffre == "2" && siegeEntrant ? "1" : "";
        return "M" + type + (nouvelleLettre == "" && nouveauChiffre == "" ? ""
            : (nouvelleLettre == "" ? lettre : nouvelleLettre) + (nouveauChiffre == "" ? chiffre : nouveauChiffre));
    }

    // LiasseCfe2016.TypeLiasse : le numéro du formulaire Cerfa, repris par le complément des bénéficiaires effectifs.
    private static string TypeLiasse(string? type, char mouvement, bool transfert, bool dernier, XElement service, XElement? physique, string c05,
        Func<string, bool> evenement)
    {
        if (type is null) return "";
        var (micro, regularisation) = MicroEntrepreneur(service, physique, c05, evenement);
        if (regularisation) return "RMic";
        if (micro && (evenement("01P") || evenement("05P")) && type != "AC") return "P0Mic";
        var lettre = type switch { "AC" => "AC", "A1" or "A2" => "P", "C1" or "C2" => "G", _ => "M" };
        if (mouvement == 'M') return lettre + (type[0] == 'C' ? "3" : "2");
        if (mouvement == 'R') return (lettre == "G" ? "M" : lettre) + (dernier ? "2" : "4");
        var chiffre = transfert || type.EndsWith('2') ? "2" : "0";
        return (lettre == "G" && chiffre == "2" ? "M" : lettre) + chiffre;
    }

    private static (bool Micro, bool Regularisation) MicroEntrepreneur(XElement service, XElement? physique, string c05, Func<string, bool> evenement)
    {
        var declare = Valeur(physique, "GCS", "MSS", "A31", "A31.1") == "O" || c05 is "X" or "Y" or "Z";
        var p07 = Valeur(physique, "ICP", "P07");
        if (p07 != "") return (p07 == "O" || declare, (p07 == "O" || declare) && evenement("24P"));
        var c43 = Valeur(service, "SIF", "C43");
        if (!evenement("01P") && !evenement("05P") && !evenement("24P"))
            return (!c43.Contains("ME=I!", StringComparison.Ordinal) && !c43.Contains("ME=R!", StringComparison.Ordinal) && Regex.Match(c43, "ME=([ON])").Groups[1].Value == "O", false);
        if (c43.Contains("ME=I!", StringComparison.Ordinal)) return (true, false);
        if (c43.Contains("ME=R!", StringComparison.Ordinal)) return (true, true);
        return (declare, declare && evenement("24P"));
    }
}
