namespace RigV3.Contrats.EcransMain;

// « Consultation judiciaire » (PROC_CJUD, mode CJUDINFOG ; web/src/ecrans/EcranConsultationJud.tsx), ecran fait main lu dans
// la base du greffe (plan « RIG v3 100 % fonctionnel », lot 6, 26/11/2026 ; marche du lot 17). Le lecteur :
// Serveur/Socle/EcransMain/LectureConsultationJud.cs.

/// <summary>Les adresses de la lecture : GET, les enrolements RPJC recus (<see cref="EnrolementsLus"/>) ; GET, le XML d'UN
/// enrolement (<see cref="FluxEnrolementLu"/>), lu a la demande comme « Visualiser le XML » de la V2.</summary>
public static class RoutesConsultationJud
{
    public const string Enrolements = "/ecrans-main/{greffe}/consultation-jud";

    public const string Xml = "/ecrans-main/{greffe}/consultation-jud/{id}/xml";

    /// <summary>POST, le geste « traiter l'enrolement » (GesteEcran : Ids = [son id], valeurs <see cref="TraitementEnrolement"/>) ;
    /// ecrit par Serveur/Socle/EcransMain/EcritureConsultationJud.cs (lot 8 du plan « parcours complet », 28/11/2026).</summary>
    public const string Traiter = "/ecrans-main/{greffe}/consultation-jud/traiter";

    /// <summary>L'adresse du XML de l'enrolement <paramref name="id"/> du greffe <paramref name="greffe"/>.</summary>
    public static string XmlPour(string greffe, int id) =>
        RoutesEcransMain.Pour(Xml, greffe).Replace("{id}", id.ToString(System.Globalization.CultureInfo.InvariantCulture));
}

/// <summary>
/// Un enrolement dematerialise recu par le RPVA (DEMAT_RPJC_ENR) : sa reference de demande, le role et le nom courant de
/// l'instance creee a son acceptation (vides avant), l'etat du flux (libelle de eDematEtat), le traitement du greffe
/// (« Accepté », « Refusé », ou « En attente » tant que la V2 n'a rien pose), le type et le motif de rejet, ses dates et le
/// numero de la demande RIG qui le porte.
/// </summary>
public sealed record EnrolementLu(int Id, string Reference, string Role, string Denomination, string EtatDemat, string EtatTraitement,
                                  string TypeRejet, DateTime? Creation, DateTime? Traitement, string MotifRejet, string Demande);

/// <summary>Les enrolements lus (au plus le plafond) et leur total.</summary>
public sealed record EnrolementsLus(EnrolementLu[] Lignes, int Total);

/// <summary>Le flux XML d'un enrolement (RPJCE_FLUX) : <paramref name="Existe"/> faux si l'enrolement n'est plus dans la base ;
/// <paramref name="Xml"/> null s'il n'a pas de flux.</summary>
public sealed record FluxEnrolementLu(int Id, bool Existe, string? Xml)
{
    /// <summary>Les anomalies que RIG v2 calcule en lisant ce XML pour creer l'instance (ETP_CJUDINFOG.Anomalie ;
    /// Serveur/Socle/EcransMain/AnomaliesEnrolement.cs) : une par ligne, vide s'il n'y en a pas ; null sans flux. Lot 17 du plan
    /// « RIG v3 complet », 28/11/2026.</summary>
    public string? Anomalies { get; init; }
}

/// <summary>
/// Les champs du geste « traiter l'enrolement », sous leurs titres de RIG v2 (OPE_CJUDINFOG.Designer.cs : MetierTitre de l'operation
/// « Saisie de la demande » et de ses champs). Etat : « A » Accepte, « R » Refuse (ULT_COMBO_ACCEPTE_REFUSE.cs:20-21) ; type de
/// rejet : MQPIECE ou PAIEMENT (OPE_CJUDINFOG.cs:87-90).
/// </summary>
public static class TraitementEnrolement
{
    public const string Section = "Saisie de la demande";
    public const string Etat = "Etat traitement";
    public const string TypeRejet = "Type rejet";
    public const string MotifRejet = "Motif rejet";

    // L'acceptation (lot 29 du plan-9ec7f16d) : ce que l'agent peut changer avant de valider. Vide, la V3 prend ce que l'avocat a transmis et ce que le greffe a regle ;
    // « Vérifier » (GesteEcran.Verifier) rend ces valeurs en propositions.
    public const string CodeAffaire = "Code affaire";
    public const string Nature = "Nature affaire";
    /// <summary>La date de l'acte (aaaa-mm-jj) ; vide, la premiere date d'assignation transmise.</summary>
    public const string DateActe = "Date de l'acte";
    /// <summary>L'abrege de l'avocat qui depose l'assignation ; vide, celui qui a fait la demande.</summary>
    public const string Deposant = "Déposant de l'assignation";
    public const string Client = "Client à facturer";
    public const string Mode = "Mode de facturation";
    public const string Articles = "Articles";
    /// <summary>« 1 » : la demande de provision part avec l'enrolement (evenement PROVISION et son courrier).</summary>
    public const string Provision = "Demande de provision";
}
