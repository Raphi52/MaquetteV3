using System.Globalization;
using System.Text.Json;
using RigV3.Contrats.EcransMain;
using static RigV3.Contrats.EcransMain.ChampsDecisionCommandeWeb;
using static RigV3.Contrats.EcransMain.RoutesTraitementCommandesWeb;

namespace RigV3Desktop.Pont;

public sealed record DecisionCw(DateOnly? DateTravail, string? Refus, string? Reserve, string? Confirmation,
    string? Remplacement, PieceCertificatLue[] Pieces, ProjetFusionLu[] Projets, string Projet,
    EtablissementCertificatLu[] Etablissements, string Etablissement, string Publication, bool OppositionPossible);

public sealed partial class SessionCommandesWeb
{
    private DecisionCommandeWebLue? decision;
    private string? confirmation;
    private string projet = "", etablissement = "", publication = "BODACC";
    private bool ouverture;
    private bool choixExplicite;

    private bool SurCertificat(CommandeRecue c) => EnBase && c.Origine != OrigineCommande.Guichet
        && c.Famille is FamilleCommande.Faillite or FamilleCommande.NonOpposition && EnCours(c);

    private void ChangerCible()
    {
        decision = null;
        confirmation = null;
        projet = etablissement = "";
        CertificatDeFaillite = CertificatDOpposition = false;
    }

    private DecisionCw? VueDecision(CommandeRecue c) => !SurCertificat(c) || decision is not { } d ? null
        : new(d.DateTravail == default ? null : d.DateTravail, d.Refus, d.Reserve, confirmation,
            CertificatDeFaillite ? "non-faillite" : CertificatDOpposition ? "non-opposition" : null,
            d.Pieces, d.Projets, projet, d.Etablissements, etablissement, publication, d.OppositionPossible);

    private static Dictionary<string, string> Cible(EntiteRapprochee cible, int id)
        => new() { [cible.NonInscrit ? ChampNonInscrit : ChampDossier] = id.ToString(CultureInfo.InvariantCulture) };

    // NéoRIG 75b5223b3, DetailCommandeWebNode.cs:1783,1832-1833,1870-1872,2049-2056.
    // Les compteurs de non-faillite désignent aussi la quantité du certificat de remplacement.
    private void AjouterChoix(CommandeRecue c, Dictionary<string, string> valeurs)
    {
        if (c.Famille == FamilleCommande.Faillite)
        {
            valeurs[ChampCertificats] = string.Join(";", Certificats.Select(kv =>
                $"{kv.Key}={kv.Value.ToString(CultureInfo.InvariantCulture)}"));
            valeurs[ChampCertificatDeFaillite] = CertificatDeFaillite ? "1" : "0";
            if (etablissement.Length > 0) valeurs[Etablissement] = etablissement;
            return;
        }
        valeurs[ChampsDecisionCommandeWeb.SousTypes] = string.Join(",", SousTypes.Order().Select(st => st switch
        {
            SousTypeCno.ReductionCapital => "CNO-RC",
            SousTypeCno.TransmissionUniverselle => "CNO-TUP",
            SousTypeCno.FusionScission => "CNO-FS",
            _ => "CNO-IP",
        }));
        valeurs[ChampQuantite] = QuantiteCno.ToString(CultureInfo.InvariantCulture);
        valeurs[Opposition] = CertificatDOpposition ? "1" : "0";
        if (!CertificatDOpposition && SousTypes.Contains(SousTypeCno.TransmissionUniverselle)) valeurs[Publication] = publication;
        if (!CertificatDOpposition && projet.Length > 0) valeurs[Projet] = projet;
    }

    internal async Task ControlerAsync(ClientServeur serveur, string greffe, string geste)
    {
        if (Selection is not { } c || !SurCertificat(c)) { decision = null; return; }
        if (geste is "SousType" or "CertificatDOpposition" or "CertificatDeFaillite" or "Compteur"
            or "ProjetFusion" or "PublicationTup" or "Etablissement")
        {
            choixExplicite = true;
            if (!SousTypes.Contains(SousTypeCno.FusionScission) || CertificatDOpposition) projet = "";
            if (Certificats[CertificatFaillite.NonRcs] == 0) etablissement = "";
        }
        else if (decision is not null && geste is not ("Relire" or "Recontroler" or "Decider" or "ConfirmerDecision")) return;

        if (Entite(c.CibleRetenue) is not { } cible || IdEnBase(cible) is not { } id) { decision = null; return; }
        async Task<DecisionCommandeWebLue> Lire(Dictionary<string, string> valeurs)
        {
            var lecture = await LectureEcransMain.LireAsync(serveur, greffe, "les certificats", (s, g) =>
                s.EnvoyerAsync<LectureDecisionCommandeWeb, DecisionCommandeWebLue>(
                    RoutesEcransMain.Pour(LectureDecisionCommandeWeb.Route, g), new(c.Id, valeurs)));
            return lecture.Valeur ?? new() { Refus = lecture.Message ?? SansControleDelivrance };
        }

        // La première lecture ne présume ni le nombre de CNO ni l'absence de faillite.
        if (decision is null)
        {
            var initiale = await Lire(Cible(cible, id));
            if (!choixExplicite && initiale.QuantiteCno > 0) QuantiteCno = initiale.QuantiteCno;
            CertificatDeFaillite = initiale.FailliteAveree;
            if (initiale.DateTravail == default) { decision = initiale; return; }
        }
        var choix = Cible(cible, id);
        AjouterChoix(c, choix);
        decision = await Lire(choix);
    }

    // CommandesWebViewModel.cs:1156-1171. Le dialogue autorise un seul clic pour le choix
    // présenté. Même un retour aux anciennes valeurs ne réutilise pas un dialogue fermé.
    internal bool IntercepterDecision(string geste, JsonElement valeur, out bool confirme)
    {
        confirme = false;
        if (geste == "SuivreAutomate") return false;
        var ouverte = confirmation;
        confirmation = null;
        if (geste == "AnnulerDecision") return true;
        if (geste == "ConfirmerDecision")
        {
            confirme = ouverte is not null && valeur.ValueKind == JsonValueKind.String && valeur.GetString() == ouverte
                && decision is { ConfirmationRequise: true, Refus: null };
            if (!confirme) Message = ("Cette confirmation n'est plus valable. Vérifiez le choix courant.", "avertissement");
            return !confirme;
        }
        if (Action(geste, valeur) != ActionCommande.Valider || Selection is not { } c || !SurCertificat(c)
            || decision is not { ConfirmationRequise: true } || BlocageValider(c, DocumentsEnCours(c)) is not null) return false;
        BandeOuverte = null;
        confirmation = Guid.NewGuid().ToString("N");
        return true;
    }

    // NéoRIG 75b5223b3, CommandesWebViewModel.cs:2099-2161. Seulement à l'ouverture,
    // jamais après une recherche libre, une modification du choix ou un refus d'écriture.
    internal bool RattacherALOuverture()
    {
        var vientDOuvrir = ouverture;
        ouverture = false;
        if (!vientDOuvrir || Selection is not { } c || !SurCertificat(c) || c.AutreGreffe.Length > 0
            || Resultat.Entites is not [var unique] || TraitementCommandes.Chiffres(c.Siren).Length != 9
            || TraitementCommandes.SirenConcorde(c, unique) != true || TraitementCommandes.GestionConcorde(c, unique) == false
            || c.CibleRetenue.Length > 0 && c.CibleRetenue != unique.Cle) return false;
        Retenir(unique);
        return true;
    }

    internal bool FailliteDOffice => Selection is { Famille: FamilleCommande.Faillite } && CertificatDeFaillite
        && decision is { FailliteAveree: true, ControleManuel: false, Refus: null, Reserve: null, ConfirmationRequise: false }
        && Volatile.Read(ref GestesEnAttente) == 0;
}
