using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

// ============================================================
// LE PANNEAU DES EDITIONS de la vue du dossier (demandes du 03/12/2026, conv-2338 :
// « fais-en un right panel comme le right panel suivi », puis « essaye plutot en bottom
// panel que se deplie aussi » -- en colonne, il se serrait a cote du suivi). Le tableau des
// editions de RIG v2 (PROC_TABLEAU_LOT3\Processus\TreeviewEditions.cs, detail
// d'OPE_DESTINATAIRE) est un panneau en BAS de la vue, sous l'arbre, le document et le suivi :
// replie, une barre ; deplie, il monte a la hauteur glissee a sa poignee. La grille des
// colonnes (StyleCorps) ne le connait pas. Rendu : web/src/plan/Editions.tsx.
// Il remplace l'ecran « Tableau des editions » (web/src/ecrans/EcranTableauEditions.tsx),
// qu'aucun bouton n'ouvrait plus depuis le retrait de la barre du haut (15/09/2026).
//
// SAISIE (/draft du 03/12/2026, proposition « Confort » retenue) : une ligne par destinataire,
// une colonne par canal (impression, coffre-fort, courriel, Tribunal digital), et dans chaque
// case un CHAMP qui porte son interrupteur. Taper une valeur allume le canal, vider le champ
// l'eteint ; l'interrupteur bascule seul. Les changements tiennent pour l'affaire pendant la
// session (EditionsModifiees).
//
// LA FILE DES EDITIONS DE LA BASE (plan-8b84ee34, lot 3, 04/12/2026). Avec le serveur, pour une
// affaire OUVERTE DEPUIS LA BASE (DossiersRcsRetenus, Pont/PlanTravailPalette.cs : son numero de
// gestion et son SIREN reels), les lignes sont ses editions EN ATTENTE, lues dans la file
// (GET RoutesEditionsAttente.Editions, lot 1, Contrats/Socle/EditionsAttente.cs) : une ligne par
// edition, dans l'ordre de la lecture. Une case que la chaine d'edition de RIG v2 ne laisse plus
// changer est FIGEE (EditionFigee : edition en cours de traitement, imprimante et lot d'une
// edition deja groupee, Tribunal digital toujours -- decision du lot 2). « Envoyer » poste les
// changements (POST RoutesEditionsAttente.Enregistrer, lot 2 : mise a jour des editions lues,
// jamais de nouvelle), dit dans la barre le message du serveur -- les editions enregistrees, ou
// son refus mot pour mot -- et relit la file apres un enregistrement. Une affaire sans edition en
// attente le dit (VideAttente).
// Sans serveur, ou pour une affaire de la demonstration (FondsDemo de Pont/PlanTravail.cs...,
// jamais rapprochee d'un numero reel), RIEN NE CHANGE : lignes de ArbreDemo.Editions, et Envoyer
// dit qu'il n'envoie rien (AvisEnvoiNonBranche).
// La barre n'a plus « Annuler », et « Valider » s'appelle « Envoyer » (demande de l'utilisateur du
// 04/12/2026, decision du plan-8b84ee34) ; les noms internes (editionsValider) restent.
//
// AJOUTER ET RETIRER UN DESTINATAIRE (demande du 05/12/2026, « faut pouvoir ajouter et supprimer un
// destinataire aussi », plan-b3b4f134 ; lot 1 : la demonstration). RIG v2, PROC_TABLEAU_LOT3\Processus\
// TreeviewEditions.cs : « Ajouter un destinataire pour cette edition » (ToolStripMenuItem_AjoutDestinataire)
// propose les destinataires de la source puis les institutionnels (OPE_ChoixDestinataire), et la nouvelle
// edition est faite sur celle de la ligne choisie (IEditionNouvelleEdition : meme document, memes reglages
// d'impression), avec la fiche du destinataire (IEditionSetDestinataire : son courriel et son coffre, le
// courriel coupe, sans agrafage) ; un destinataire qui a deja ce document est ignore. « Supprimer le
// destinataire » marque la ligne (IsSupprimee) sans la retirer, « Restaurer » la remet. ICI : le geste
// « editionAjouterDestinataire » ajoute la ligne en fin de tableau (les lignes lues gardent leur place,
// ChangementsEditions les apparie par rang), marquee Nouvelle ; « editionSupprimer » / « editionRetablir »
// basculent Retiree. Le tout tient dans EditionsModifiees, comme les autres changements ; une ligne retiree
// ne se modifie plus et ne compte pas dans les erreurs.
// AVEC LA BASE (lot 4) : le bouton propose les destinataires que la lecture de la file rend (EditionsAttenteLues.
// DestinatairesProposables, lot 2) ; seule une edition que la lecture dit Supprimable a sa corbeille, les autres
// portent son motif (IsEditionSupprimable de RIG v2). La nouvelle edition est faite sur l'edition LUE du document
// choisi (AjoutEditionAttente.Modele, retenu dans AjoutsEditions) ; un document qu'aucune edition lue ne porte est un
// des DocumentsProposables de la lecture (lot 2), envoye par son code (AjoutEditionAttente.Document) sur la premiere
// edition lue encore active ; celui que seule une ligne ajoutee porte reprend l'ajout de cette ligne (modele et code), jamais
// un homonyme retrouve par son libelle. Ses cases restent figees jusqu'a la relecture, l'envoi ne portant que son destinataire. Rien n'est ecrit avant « Envoyer », qui poste ensemble changements,
// ajouts et retraits (lot 3, une transaction), puis relit la file.
//
// LE MODELE DU COURRIEL (demande du 10/12/2026, conv-2444 : un courriel coche sans modele etait refuse par le serveur, et le panneau
// n'avait aucun moyen d'en choisir un). RIG v2 : la colonne « modele » du tableau (TreeviewEditions._GetMails, les EMAIL_MODEL du
// greffe sauf ceux reserves a Amitel) et TreeviewDestinataire.ModeleEmail. ICI : DetailEdition.ModeleCourriel, lu de Courriel.Nature,
// change par le geste « editionModifier » (canal « mel », champ modele), envoye en ChangementEditionAttente.ModeleCourriel ; la liste
// vient de SuggestionsEditions.Modeles. Un courriel coche sans modele bloque Envoyer (SansModeleCourriel), comme le serveur.
//
// LE MODE D'ENVOI POSTAL (plan-b3a40c25 lot 3) : une edition de la base porte le mode que la lecture traduit du masque de RIG v2
// (ImpressionAttente.ModeEnvoi -> LigneEdition.ModeEnvoi). Il ne s'y change pas : RIG v2 le pose a la creation de l'edition (en-tete de
// Serveur/Socle/EcransGeneres/EcrivainEditionsAttente.cs, MODE D'ENVOI). Son choix Simple · LR · LRAR est fige a part (EditionFigee du
// canal « mode », motif ModeEnvoiEdition.Fige, celui du refus du serveur) : la case Impression reste libre. Sur la demonstration, il change.
//
// CE QUE L'AGENT A CHANGE REVIENT APRES UNE FERMETURE (plan-faba250a, lot 12, 23/12/2026). Pour une affaire de la base, chaque changement
// est depose aussitot (GarderEditions, Pont/SaisieTenue.cs) : par edition lue, les seuls champs changes avec leur valeur d'avant ; les
// editions retirees ; les ajouts. Jamais la file ni les fiches. Le depot fait foi : a chaque ouverture la file est relue et la saisie se
// repose dessus (ReposerEditions), qui dit ce qui ne se repose pas. Rien ne part tout seul. La demonstration reste en memoire.
// fix-ok: fonction ecrite en plusieurs pas, pas un correctif ; la reponse de la file se pose sur AffaireChargee et non
// DossierOuvert, nul quand l'agent est sur un autre onglet (SuivreOngletActif reprend AffaireChargee sans EditionsDe).
// fix-ok: pas un correctif -- l'ajout et le retrait d'un destinataire (plan-b3b4f134 lot 1), ecrits en plusieurs pas.
// fix-ok: pas un correctif -- le branchement sur la base (plan-b3b4f134 lot 4), ecrit en plusieurs pas ; le rouge mesure avant
// (PlanTravailCheck, 05/12/2026) : destinataires proposes vides et motif SuppressionNonBranchee sur toute ligne lue.
// ============================================================
public sealed partial class SessionPlanTravail
{
    /// <summary>Les editions de l'affaire ouverte, posees a son ouverture (OuvrirDossier).</summary>
    private LigneEdition[] Editions = [];

    /// <summary>Les editions changees a la main, par numero d'affaire : celles de la demonstration, que rouvrir l'affaire retrouve pendant
    /// la session, et celles de la base pendant leur envoi. Hors envoi, celles de la base reviennent du depot (ReposerEditions).</summary>
    private readonly Dictionary<string, LigneEdition[]> EditionsModifiees = new(StringComparer.Ordinal);

    /// <summary>Le panneau des editions est replie en bas (geste « editionsReplier ») : il n'en
    /// reste qu'une barre, qui le rouvre et garde le nombre d'editions. Replie au depart -- la vue
    /// a deja l'arbre, les donnees, le document et le suivi -- et d'une affaire a l'autre, comme
    /// le suivi.</summary>
    private bool EditionsReplie = true;

    /// <summary>La hauteur du panneau deplie, en pixels, poignee et barre comprises : glissee a sa
    /// poignee (geste « editionsHauteur »), elle tient d'une affaire a l'autre. Au depart, de quoi
    /// voir cinq editions aux lignes « Confort » (48 px).</summary>
    private double HauteurEditions = HauteurEditionsDepart;
    private const double HauteurEditionsDepart = 360;
    /// <summary>Assez pour la barre et deux editions ; au-dela du maximum, la feuille plafonne
    /// encore le panneau a une part de la fenetre (rig-accueil.css), que le C# ne connait pas.</summary>
    private const double HauteurEditionsMin = 160;
    private const double HauteurEditionsMax = 900;

    /// <summary>La hauteur glissee a la poignee du panneau, bornee.</summary>
    private void RegleHauteurEditions(double hauteur)
        => HauteurEditions = Math.Clamp(hauteur, HauteurEditionsMin, HauteurEditionsMax);

    // ================= La file des editions de la base (plan-8b84ee34, lot 3) =================

    /// <summary>Les editions en attente lues dans la file de la base, par numero d'affaire : la lecture qui a pose les
    /// lignes du tableau, dans le meme ordre (une ligne par edition, sans groupe). Elle donne l'identifiant de chaque
    /// edition, ses cases figees, et le point de depart de ce qu'Envoyer poste.</summary>
    private readonly Dictionary<string, EditionAttenteLue[]> EditionsLues = new(StringComparer.Ordinal);

    /// <summary>Les destinataires qu'on peut ajouter, rendus par la meme lecture, par numero d'affaire (EditionsAttenteLues.
    /// DestinatairesProposables, plan-b3b4f134 lot 2) : ils valent pour l'affaire, pas pour le greffe.</summary>
    private readonly Dictionary<string, DestinataireProposable[]> DestinatairesLus = new(StringComparer.Ordinal);

    /// <summary>Les documents de la source rendus par la meme lecture, par numero d'affaire (EditionsAttenteLues.DocumentsProposables,
    /// plan-b3b4f134 lot 2) : ceux qu'on peut envoyer a un destinataire ajoute, en plus de ceux des editions lues.</summary>
    private readonly Dictionary<string, DocumentProposable[]> DocumentsLus = new(StringComparer.Ordinal);

    /// <summary>Les destinataires ajoutes a une affaire de la base et pas encore envoyes, par numero d'affaire : le k-ieme est la
    /// ligne EditionsLues.Length + k du tableau (les ajouts vont en fin de tableau, rien ne s'y insere avant la relecture).</summary>
    private readonly Dictionary<string, AjoutEditionAttente[]> AjoutsEditions = new(StringComparer.Ordinal);

    /// <summary>Les imprimantes du greffe que le tableau des editions de RIG v2 accepte, rendues par la derniere lecture de la file
    /// (EditionsAttenteLues.Imprimantes) : le menu « Ajouter une imprimante » de la colonne Impression, pour une affaire de la base.</summary>
    private string[] ImprimantesDuGreffe = [];

    /// <summary>Les imprimantes du greffe que la meme lecture ne propose pas, avec leur raison (EditionsAttenteLues.ImprimantesEcartees) :
    /// le menu « Ajouter une imprimante » les montre en rouge sans les laisser choisir.</summary>
    private ImprimanteEcartee[] ImprimantesEcarteesDuGreffe = [];

    /// <summary>Lit les imprimantes installees sur le poste (ImprimantesDuPoste.LireAsync), branche par la fenetre (Racines.cs) ;
    /// absente dans un banc, ou le menu ne montre que celles du greffe.</summary>
    public Func<CancellationToken, Task<LecturePoste>>? LireImprimantesPoste { get; set; }

    /// <summary>La derniere lecture des imprimantes du poste ; null tant qu'elle n'est pas revenue. Relancee a chaque lecture de la
    /// file : une imprimante rebranchee ou remise en ligne entre deux affaires s'y voit.</summary>
    private LecturePoste? ImprimantesPoste;
    private bool LecturePosteLancee;

    /// <summary>Les coffres-forts que le greffe connait, rendus par la meme lecture (EditionsAttenteLues.CoffresForts) : le menu
    /// « Ajouter un coffre-fort » de la colonne Coffre-fort.</summary>
    private CoffreFortGreffe[] CoffresDuGreffe = [];

    /// <summary>Les modeles de courriel que le greffe propose, rendus par la meme lecture (EditionsAttenteLues.ModelesCourriel) : la liste
    /// « modele » de la colonne Courriel.</summary>
    private ModeleCourrielEdition[] ModelesDuGreffe = [];

    /// <summary>Les natures de document du Tribunal digital (EditionsAttenteLues.NaturesTribunal) ; null : l'annuaire n'est pas branche, sa case est figee.</summary>
    private NatureTribunalDigital[]? NaturesDuGreffe;

    /// <summary>Les lignes de l'affaire ouverte viennent de la file de la base (et non de la demonstration).</summary>
    private bool EditionsDeLaBase;

    /// <summary>Ce que le tableau dit quand il n'a aucune edition.</summary>
    private string VideEditions = VideDemonstration;
    internal const string VideDemonstration = "Aucune édition sur ce dossier.";
    internal const string VideLecture = "Lecture des éditions en attente…";
    internal const string VideAttente = "Aucune édition en attente";

    /// <summary>L'affaire dont l'envoi est parti et dont la reponse (puis la relecture) n'est pas arrivee : son tableau
    /// ne bouge plus jusque-la ; null sinon.</summary>
    private string? EnvoiEditions;
    internal const string AvisEnvoi = "Envoi des éditions…";

    /// <summary>Les envois que le serveur a acceptes (DossierVue.EditionsEnvois) : jamais ceux de la demonstration, ou rien ne part.</summary>
    private int EnvoisReussis;

    /// <summary>La derniere lecture ou le dernier envoi parti vers la file : un banc l'attend avant de relire la vue.</summary>
    public Task EchangeEditions { get; private set; } = Task.CompletedTask;

    /// <summary>L'affaire <paramref name="d"/> vue de la file de la base : le serveur et le greffe de la session, et
    /// l'affaire telle que la base l'a rendue (numero de gestion et SIREN reels). Null sans serveur, sans greffe, ou
    /// pour une affaire qui n'a pas ete ouverte depuis la base -- la demonstration, jamais rapprochee d'un numero reel.</summary>
    private (ClientServeur Serveur, string Greffe, Dossier Affaire)? FileDe(Dossier d)
        => Base() is (var serveur, var greffe) && DossiersRcsRetenus().FirstOrDefault(a => a.Numero == d.Numero) is { } affaire
            ? (serveur, greffe, affaire)
            : null;

    /// <summary>Les editions d'une affaire a son ouverture : pour une affaire de la base, la lecture de la file (le tableau dit qu'il lit,
    /// puis montre ce qu'elle rend, la saisie gardee reposee dessus), sauf pendant leur envoi ; sinon celles de la demonstration, telles
    /// qu'on les a changees pendant la session.</summary>
    private LigneEdition[] EditionsDe(Dossier d)
    {
        AvisEditions = RepriseEditions = null;
        var file = FileDe(d);
        EditionsDeLaBase = file is not null;
        if (file is null)
        {
            VideEditions = VideDemonstration;
            return EditionsModifiees.TryGetValue(d.Numero, out var demo) ? demo : ArbreDemo.Editions(d.Numero, d.Objet);
        }
        VideEditions = VideAttente;
        if (EnvoiEditions == d.Numero && EditionsModifiees.TryGetValue(d.Numero, out var lignes)) return lignes;
        EditionsLues.Remove(d.Numero);
        Editions = [];
        VideEditions = VideLecture;
        LireFile(file.Value);
        // Une reponse deja la (un banc, un serveur en memoire) a pose les lignes : elles sont rendues telles quelles.
        return Editions;
    }

    private void LireFile((ClientServeur Serveur, string Greffe, Dossier Affaire) file)
        => EchangeEditions = LireFileAsync(file.Serveur, file.Greffe, file.Affaire);

    /// <summary>Lit les editions en attente de <paramref name="affaire"/>, puis pose la reponse sur le fil de la page.</summary>
    private async Task LireFileAsync(ClientServeur serveur, string greffe, Dossier affaire)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les éditions en attente",
            (s, g) => s.LireAsync<EditionsAttenteLues>(RoutesEditionsAttente.Pour(g, affaire.Numero, affaire.Siren)));
        Planifier(() => PoserLecture(affaire.Numero, lu));
    }

    /// <summary>La lecture de la file arrive : ses editions remplacent les lignes de l'affaire, et les changements non
    /// envoyes se reposent dessus (ReposerEditions) ; une affaire non rattachee, ou un serveur qui ne repond pas, laisse le tableau vide avec
    /// le motif du serveur.</summary>
    private void PoserLecture(string numero, LectureEcranMain<EditionsAttenteLues> lu)
    {
        EditionsModifiees.Remove(numero);
        AjoutsEditions.Remove(numero);
        LigneEdition[] lignes = [];
        string vide;
        if (lu.DuServeur && lu.Valeur is { Rattachee: true } file)
        {
            EditionsLues[numero] = file.Lignes;
            DestinatairesLus[numero] = file.DestinatairesProposables ?? [];
            DocumentsLus[numero] = file.DocumentsProposables ?? [];
            ImprimantesDuGreffe = file.Imprimantes ?? [];
            ImprimantesEcarteesDuGreffe = file.ImprimantesEcartees ?? [];
            CoffresDuGreffe = file.CoffresForts ?? [];
            ModelesDuGreffe = file.ModelesCourriel ?? [];
            NaturesDuGreffe = file.NaturesTribunal;
            LecturePosteLancee = false;
            lignes = [.. file.Lignes.Select(LigneDeLaFile)];
            vide = VideAttente;
        }
        else
        {
            EditionsLues.Remove(numero);
            DestinatairesLus.Remove(numero);
            DocumentsLus.Remove(numero);
            vide = lu.Valeur?.Motif ?? lu.Message ?? VideAttente;
        }
        // L'affaire dont la vue est chargee : ouverte, ou quittee pour un autre onglet d'ou on la reprendra telle quelle.
        if (AffaireChargee?.Numero != numero || !EditionsDeLaBase) return;
        Editions = lignes;
        VideEditions = vide;
        ReposerEditions(numero);
    }

    /// <summary>Une edition en attente vue comme une ligne du tableau : le destinataire et le document que porte la
    /// demande d'edition, ses quatre canaux, l'imprimante qui servira, le lot (file differee) et le modele du courriel
    /// (Courriel.Nature), et son identifiant, par lequel son document produit se montre (IdEdition, plan-5f5dda2c lot 5).
    /// Elle se retire si la lecture la dit Supprimable ; sinon NonSupprimable porte le motif du
    /// serveur (RIG v2, IsEditionSupprimable), a defaut celui de sa phase, a defaut SuppressionNonLue (un serveur qui ne
    /// lit pas encore ce verdict).</summary>
    private static LigneEdition LigneDeLaFile(EditionAttenteLue e)
        => new(e.Destinataire.Designation, e.Document, false, e.CoffreFort.Coche, e.TribunalDigital.Coche, e.Courriel.Coche,
               e.Impression.Exemplaires ?? 0, e.Impression.Coche, e.Impression.Imprimante, "", false, false, e.Lot, false,
               2, false,
               new DetailEdition(e.Destinataire.Designation, "", AdresseLue(e.Destinataire.BlocAdresse), e.Destinataire.TypePapier, "", "",
                                 e.CoffreFort.Nature, e.CoffreFort.Cible, e.TribunalDigital.Nature, e.TribunalDigital.Cible, "",
                                 e.Courriel.Cible, false, "", e.Courriel.Nature),
               NonSupprimable: e.Supprimable ? null : e.MotifNonSupprimable ?? MotifPhase(e) ?? SuppressionNonLue,
               ModeEnvoi: e.Impression.ModeEnvoi, IdEdition: e.Id);

    /// <summary>Le motif d'une edition dont le serveur ne dit pas si elle se retire (EditionAttenteLue.Supprimable faux, sans motif :
    /// un serveur d'avant le lot 2 du plan-b3b4f134) : elle ne se retire pas d'ici, faute du verdict de RIG v2.</summary>
    internal const string SuppressionNonLue =
        "Le serveur ne dit pas si cette édition peut être retirée : elle ne se retire pas d'ici.";

    /// <summary>Pourquoi les cases d'une ligne ajoutee a une affaire de la base ne bougent pas avant Envoyer : l'ajout ne porte que son
    /// destinataire et son modele (AjoutEditionAttente), aucun reglage.</summary>
    internal const string NouvelleNonReglable =
        "Nouvelle édition : elle est créée à « Envoyer » ; ses cases se règlent une fois relue.";

    /// <summary>Pourquoi rien ne se change plus sur une edition lue que la chaine d'edition de RIG v2 traite ou a traitee
    /// (phase en cours, ou plus en attente) ; null tant qu'elle attend.</summary>
    private static string? MotifPhase(EditionAttenteLue e)
        => e.Impression.Modifiable ? null
         : e.EnCours ? $"En cours de traitement par la chaîne d'édition de RIG v2 (phase « {e.LibellePhase} ») : rien n'y est modifiable."
         : $"Plus en attente (phase « {e.LibellePhase} ») : rien n'y est modifiable.";

    /// <summary>Les cases du tableau qu'on ne peut plus changer (editions lues dans la file), puis toutes celles des lignes ajoutees
    /// (NouvelleNonReglable) ; aucune sur la demonstration.</summary>
    private EditionFigee[] FigeesEditions()
    {
        if (!EditionsDeLaBase || DossierOuvert is not { } d || !EditionsLues.TryGetValue(d.Numero, out var lues)) return [];
        var ajoutees = Enumerable.Range(lues.Length, Math.Max(0, Editions.Length - lues.Length))
            .SelectMany(ligne => CanauxEditions.Select(canal => new EditionFigee(ligne, canal, false, NouvelleNonReglable)));
        return [.. lues.Take(Editions.Length).SelectMany(Figees), .. ajoutees];
    }

    /// <summary>« Pas de tribunal », le choix « aucun » de la liste Tribunal digital de RIG v2 (OPE_DESTINATAIRE) : pas une cible
    /// (le champ le montre vide, AUCUN_TRIBUNAL de web/src/plan/Editions.tsx), donc jamais suggere.</summary>
    private const string AucunTribunal = "Pas de tribunal";

    /// <summary>
    /// Ce que chaque champ du tableau suggere pendant la saisie (demande du 04/12/2026 : « faut de l'autocomplete dans mon panel
    /// d'editions ») : par canal, la liste COURTE du champ -- les valeurs que portent les editions de l'affaire TELLES QUE LUES (la file de
    /// la base, ou la demonstration ; jamais la saisie en cours, dont chaque frappe se proposerait elle-meme) et celles que l'agent a
    /// AJOUTEES (AccueilEtat.ValeursEditions), sur toutes ses affaires. Le courriel propose une adresse a la fois (une case en porte
    /// plusieurs, separees par « ; »).
    /// Puis le CATALOGUE du bouton « Ajouter » en bas de la liste (demande du 05/12/2026 : « un bouton ajouter qui ouvrait un menu qui
    /// permettait de trouver notre imprimante ou notre coffre-fort existant ») : les imprimantes du greffe que RIG v2 accepte
    /// (EditionsAttenteLues.Imprimantes ; ArbreDemo.Imprimantes sur la demonstration) et ses coffres-forts (EditionsAttenteLues.CoffresForts ;
    /// ArbreDemo.CoffresForts). Elles ne sont plus dans la liste courte : on les y AJOUTE par ce menu.
    /// Rien n'en est tu (demande du 09/12/2026 : « faut que l'utilisateur voie son imprimante dans la liste mais en rouge avec un
    /// message qui dit pourquoi c'est pas joignable ») : apres celles que RIG accepte, les imprimantes du greffe qu'il ecarte, puis
    /// celles du poste qu'il ne connait pas, chacune avec sa raison (CatalogueImprimantes).
    /// Enfin les MODELES DE COURRIEL du greffe (demande du 10/12/2026), la liste « modele » de la colonne Courriel : le type, et son
    /// libelle d'ecran en detail (EditionsAttenteLues.ModelesCourriel ; ArbreDemo.ModelesCourriel sur la demonstration).
    /// </summary>
    private SuggestionsEditions SuggestionsDesEditions(Dossier d)
    {
        string[] imprimantes;
        ImprimanteEcartee[] ecartees = [];
        CoffreFortGreffe[] coffres;
        ModeleCourrielEdition[] modeles;
        LigneEdition[] lues;
        if (EditionsDeLaBase)
        {
            imprimantes = ImprimantesDuGreffe;
            ecartees = ImprimantesEcarteesDuGreffe;
            coffres = CoffresDuGreffe;
            modeles = ModelesDuGreffe;
            lues = EditionsLues.TryGetValue(d.Numero, out var file) ? [.. file.Select(LigneDeLaFile)] : [];
        }
        else
        {
            imprimantes = ArbreDemo.Imprimantes;
            coffres = [.. ArbreDemo.CoffresForts.Select(c => new CoffreFortGreffe(c.Nom, c.Titulaires))];
            modeles = [.. ArbreDemo.ModelesCourriel.Select(m => new ModeleCourrielEdition(m.Type, m.Libelle))];
            lues = ArbreDemo.Editions(d.Numero, d.Objet);
        }
        var destinataires = lues.Where(e => !e.EstGroupe).ToArray();
        var ajoutees = Etat.ValeursEditions;
        IEnumerable<string?> Ajoutees(string canal) => ajoutees.TryGetValue(canal, out var v) ? v : [];
        static string[] Valeurs(IEnumerable<string?> valeurs)
            => [.. valeurs.Select(v => (v ?? "").Trim()).Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
        static IEnumerable<string?> Triees(IEnumerable<string?> valeurs) => valeurs.Order(StringComparer.OrdinalIgnoreCase);
        return new(
            Valeurs(Triees(destinataires.Select(e => e.Imprimante).Concat(Ajoutees("imp")))),
            Valeurs(Triees(destinataires.Select(e => e.Detail?.CoffreFort).Concat(Ajoutees("cof")))),
            Valeurs(Triees(destinataires.Select(e => e.Detail?.Courriel).Concat(Ajoutees("mel")).SelectMany(c => (c ?? "").Split(';')))),
            Valeurs(Triees(destinataires.Select(e => e.Detail?.TribunalDigital).Concat(Ajoutees("trib")).Where(t => t?.Trim() != AucunTribunal))),
            new CatalogueEditions(
                CatalogueImprimantes(Valeurs(imprimantes), ecartees),
                [.. coffres.Where(c => c.Nom.Trim().Length > 0).Select(c => new EntreeCatalogue(c.Nom.Trim(), string.Join(" · ", c.Titulaires)))]),
            [.. modeles.Where(m => m.Type.Trim().Length > 0).Select(m => new EntreeCatalogue(m.Type, m.Libelle.Trim()))],
            EditionsDeLaBase ? [.. (NaturesDuGreffe ?? []).Select(n => new EntreeCatalogue(n.Valeur, n.Libelle))] : []);
    }

    /// <summary>Le titre des imprimantes du greffe dans le menu « Ajouter une imprimante ».</summary>
    internal const string GroupeGreffe = "Imprimantes du greffe";

    /// <summary>Le titre des imprimantes du poste dans le meme menu.</summary>
    internal const string GroupePoste = "Installées sur ce poste";

    /// <summary>Pourquoi une imprimante du poste ne se choisit pas : c'est le serveur d'impression de RIG qui imprime, et il ne
    /// connait que les imprimantes du greffe (note Brain rigapplication-imprimante-d-une-ligne-d-edition).</summary>
    internal const string ImprimanteInconnueDeRig =
        "Inconnue de RIG pour ce greffe : installée sur ce poste seulement, le serveur d'impression de RIG ne peut pas l'utiliser.";

    /// <summary>
    /// Le menu « Ajouter une imprimante » : celles que RIG accepte (<paramref name="proposees"/>), puis, en rouge et sans pouvoir les
    /// choisir, celles du greffe qu'il ecarte (<paramref name="ecartees"/>, leur raison) et celles du poste qu'il ne connait pas (par
    /// leur nom complet ou leur nom court), avec la panne que Windows leur voit. Une lecture du poste qui a echoue se dit sur une
    /// entree rouge de son groupe. La lecture du poste part au premier menu construit, et le menu se redessine a son retour.
    /// </summary>
    private EntreeCatalogue[] CatalogueImprimantes(string[] proposees, ImprimanteEcartee[] ecartees)
    {
        LancerLecturePoste();
        var greffe = proposees.Select(i => new EntreeCatalogue(i, "", GroupeGreffe))
            .Concat(ecartees.Select(e => new EntreeCatalogue(e.Nom, "", GroupeGreffe, e.Motif)));
        var connues = proposees.Concat(ecartees.Select(e => e.Nom)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var poste = ImprimantesPoste is { } lu
            ? lu.Echec is { } echec
                ? [new EntreeCatalogue("Imprimantes de ce poste", "", GroupePoste, echec)]
                : lu.Imprimantes.Where(i => !connues.Contains(i.Nom) && !connues.Contains(i.NomCourt))
                    .Select(i => new EntreeCatalogue(i.Nom, "", GroupePoste,
                                                     ImprimanteInconnueDeRig + (i.Panne is { } p ? $" Windows la dit aussi : {p}." : "")))
            : Enumerable.Empty<EntreeCatalogue>();
        return [.. greffe, .. poste];
    }

    /// <summary>Lance la lecture des imprimantes du poste si elle n'est pas en cours ; son retour redessine la page.</summary>
    private void LancerLecturePoste()
    {
        if (LecturePosteLancee || LireImprimantesPoste is not { } lire) return;
        LecturePosteLancee = true;
        _ = LirePosteAsync(lire);
    }

    private async Task LirePosteAsync(Func<CancellationToken, Task<LecturePoste>> lire)
    {
        var lu = await lire(CancellationToken.None);
        Planifier(() => ImprimantesPoste = lu);
    }

    /// <summary>Les canaux du tableau des editions, tels que l'ecran les nomme (web/src/plan/Editions.tsx, CANAUX).</summary>
    private static readonly string[] CanauxEditions = ["imp", "cof", "mel", "trib"];

    /// <summary>Une valeur ajoutee aux suggestions d'un canal (geste « editionAjouterValeur », bouton « Ajouter » de la liste d'un
    /// champ) : le canal et la valeur.</summary>
    private sealed record GesteValeurEdition(string Canal, string Valeur);

    /// <summary>Retient la valeur dans les preferences de l'agent (AccueilEtat.MemoriserValeurEdition) : elle est proposee
    /// tout de suite, sur chaque ligne et chaque affaire, et aux prochaines sessions. Un canal inconnu ne retient rien.</summary>
    private void AjouterValeurEdition(GesteValeurEdition g)
    {
        if (!CanauxEditions.Contains(g.Canal) || string.IsNullOrWhiteSpace(g.Valeur)) return;
        Etat.ValeursEditions = AccueilEtat.MemoriserValeurEdition(g.Canal, g.Valeur);
    }

    /// <summary>Ce que la chaine d'edition de RIG v2 ne laisse plus changer sur l'edition de la ligne <paramref name="ligne"/>
    /// (tableau phases x canaux de Serveur/Socle/EcransGeneres/LecteurEditionsAttente.cs, refus de EcrivainEditionsAttente.cs).</summary>
    private IEnumerable<EditionFigee> Figees(EditionAttenteLue e, int ligne)
    {
        if (MotifPhase(e) is { } motif)
        {
            foreach (var canal in new[] { "imp", "cof", "mel", "trib" }) yield return new(ligne, canal, false, motif);
            yield break;
        }
        if (!e.Impression.ImprimanteModifiable)
            yield return new(ligne, "imp", true,
                $"Déjà dans le groupe d'impression {e.Groupe} : elle s'imprime sur l'imprimante et dans le lot du groupe, qui ne se changent plus.");
        // Lot 3 du plan-b3a40c25 : le mode d'envoi ne change jamais sur une edition deja en file (RIG v2 le pose a sa creation).
        yield return new(ligne, CanalModeEnvoi, false, ModeEnvoiEdition.Fige);
        var phase = $"Non modifiable dans la phase « {e.LibellePhase} ».";
        if (!e.CoffreFort.Modifiable) yield return new(ligne, "cof", false, phase);
        if (!e.Courriel.Modifiable) yield return new(ligne, "mel", false, phase);
        // Lot 29 du plan-9ec7f16d : la case se coche si l'annuaire des comptes est branche ; son SIREN ou son identifiant vient de lui, il ne se tape pas.
        if (NaturesDuGreffe is null) yield return new(ligne, "trib", false, TribunalDigitalEdition.SansAnnuaire);
        else if (!e.TribunalDigital.Modifiable) yield return new(ligne, "trib", false, phase);
        else yield return new(ligne, "trib", true, CompteDuPortail);
    }

    /// <summary>Ce qui a change sur chaque edition lue depuis sa lecture : une entree par edition changee, null pour ce
    /// qui n'a pas bouge (ChangementEditionAttente). Le lot ne se change pas ici ; une edition
    /// retiree part dans les retraits, sans ses changements (l'ecriture refuse une edition changee et retiree).</summary>
    private ChangementEditionAttente[] ChangementsEditions(EditionAttenteLue[] lues)
    {
        var changements = new List<ChangementEditionAttente>();
        for (var i = 0; i < Math.Min(lues.Length, Editions.Length); i++)
            if (!Editions[i].Retiree && ChangementDe(lues[i], Editions[i]) is { } c) changements.Add(c);
        return [.. changements];
    }

    /// <summary>Ce qui a change sur UNE edition depuis sa lecture, retiree ou non ; null : rien.</summary>
    private static ChangementEditionAttente? ChangementDe(EditionAttenteLue lue, LigneEdition e)
    {
        static string T(string? s) => (s ?? "").Trim();
        static bool? Coche(bool avant, bool apres) => avant == apres ? null : apres;
        static string? Cible(string avant, string? apres) => T(avant) == T(apres) ? null : T(apres);
        // L'adresse part nettoyee, celle que le serveur juge et garde ; des espaces ou des « ; » en trop ne sont pas un changement.
        static string? Adresses(string avant, string? apres)
            => AdresseCourriel.Nettoyer(avant) == AdresseCourriel.Nettoyer(apres) ? null : AdresseCourriel.Nettoyer(apres);
        var c = new ChangementEditionAttente(lue.Id,
            Impression: Coche(lue.Impression.Coche, e.Imprimer),
            Exemplaires: e.Exemplaires == (lue.Impression.Exemplaires ?? 0) ? null : e.Exemplaires,
            Imprimante: Cible(lue.Impression.Imprimante, e.Imprimante),
            CoffreFort: Coche(lue.CoffreFort.Coche, e.CoffreFort),
            NomCoffreFort: Cible(lue.CoffreFort.Cible, e.Detail?.CoffreFort),
            Courriel: Coche(lue.Courriel.Coche, e.EnvoiParMail),
            AdresseCourriel: Adresses(lue.Courriel.Cible, e.Detail?.Courriel),
            ModeleCourriel: Cible(lue.Courriel.Nature, e.Detail?.ModeleCourriel),
            TribunalDigital: Coche(lue.TribunalDigital.Coche, e.TribunalDigital),
            NatureTribunal: Cible(lue.TribunalDigital.Nature, e.Detail?.NatureTribunalDigital));
        return c == new ChangementEditionAttente(lue.Id) ? null : c;
    }

    // ================= Ce que l'agent a change, garde puis repose (plan-faba250a, lot 12) =================

    /// <param name="Avant">La valeur que l'agent avait sous les yeux.</param>
    private sealed record ChampEditionGarde(string Avant, string Apres);
    /// <summary>Une edition lue, par son identifiant, et ses seuls champs changes (ChampsGardes).</summary>
    private sealed record EditionGardee(int Id, Dictionary<string, ChampEditionGarde> Champs);
    /// <param name="Parti">Envoye au serveur, dont la reponse n'est pas arrivee : l'agent verifie avant d'envoyer de nouveau.</param>
    private sealed record EditionsGardees(EditionGardee[] Changees, int[] Retirees, AjoutEditionAttente[] Ajouts, bool Parti);

    /// <summary>Un champ du tableau : son nom dans la saisie et pour l'agent, sa case (<paramref name="Cible"/> : ce qu'une case figee sur sa
    /// seule cible ne laisse plus changer), sa valeur lue, celle d'un changement (null : pas change), et comment la poser sur une ligne.</summary>
    private sealed record ChampDesEditions(string Code, string Libelle, string Canal, bool Cible, Func<EditionAttenteLue, string> Lue,
                                           Func<ChangementEditionAttente, string?> Change, Func<LigneEdition, string, LigneEdition> Poser);

    private const string Allume = "oui", Eteint = "non";
    private static string Case(bool coche) => coche ? Allume : Eteint;
    private static string? Case(bool? coche) => coche is { } c ? Case(c) : null;
    private static LigneEdition AvecDetail(LigneEdition e, Func<DetailEdition, DetailEdition> changer) => e.Detail is { } d ? e with { Detail = changer(d) } : e;

    private static readonly ChampDesEditions[] ChampsGardes =
    [
        new("impression", "impression", "imp", false, l => Case(l.Impression.Coche), c => Case(c.Impression), (e, v) => e with { Imprimer = v == Allume }),
        new("exemplaires", "exemplaires", "imp", false, l => $"{l.Impression.Exemplaires ?? 0}", c => c.Exemplaires?.ToString(),
            (e, v) => int.TryParse(v, out var n) ? e with { Exemplaires = n } : e),
        new("imprimante", "imprimante", "imp", true, l => l.Impression.Imprimante.Trim(), c => c.Imprimante, (e, v) => e with { Imprimante = v }),
        new("coffre", "coffre-fort", "cof", false, l => Case(l.CoffreFort.Coche), c => Case(c.CoffreFort), (e, v) => e with { CoffreFort = v == Allume }),
        new("nomCoffre", "nom du coffre-fort", "cof", true, l => l.CoffreFort.Cible.Trim(), c => c.NomCoffreFort, (e, v) => AvecDetail(e, d => d with { CoffreFort = v })),
        new("courriel", "envoi par courriel", "mel", false, l => Case(l.Courriel.Coche), c => Case(c.Courriel), (e, v) => e with { EnvoiParMail = v == Allume }),
        new("adresse", "courriel", "mel", true, l => AdresseCourriel.Nettoyer(l.Courriel.Cible), c => c.AdresseCourriel, (e, v) => AvecDetail(e, d => d with { Courriel = v })),
        new("modele", "modèle du courriel", "mel", true, l => l.Courriel.Nature.Trim(), c => c.ModeleCourriel, (e, v) => AvecDetail(e, d => d with { ModeleCourriel = v })),
        new("tribunal", "Tribunal digital", "trib", false, l => Case(l.TribunalDigital.Coche), c => Case(c.TribunalDigital), (e, v) => e with { TribunalDigital = v == Allume }),
        new("natureTribunal", "nature au Tribunal digital", "trib", false, l => l.TribunalDigital.Nature.Trim(), c => c.NatureTribunal, (e, v) => AvecDetail(e, d => d with { NatureTribunalDigital = v })),
    ];

    /// <summary>Ce que le panneau dit d'une saisie revenue, avec « Repartir à vide » (DossierVue.EditionsReprise) ; null : rien.</summary>
    private string? RepriseEditions;

    /// <summary>Les affaires dont un envoi est parti sans reponse : leur saisie le porte jusqu'a une reponse ou « Repartir à vide ».</summary>
    private readonly HashSet<string> EnvoisSansReponse = new(StringComparer.Ordinal);

    /// <summary>Les ajouts encore presents : une ligne ajoutee puis retiree ne part pas, et ne se garde pas.</summary>
    private AjoutEditionAttente[] AjoutsPresents(string numero, EditionAttenteLue[] lues)
        => [.. AjoutsEditions.GetValueOrDefault(numero, []).Where((_, k) => lues.Length + k < Editions.Length && !Editions[lues.Length + k].Retiree)];

    /// <summary>Les editions lues que l'agent a retirees.</summary>
    private int[] Retraits(EditionAttenteLue[] lues) => [.. lues.Take(Editions.Length).Where((_, i) => Editions[i].Retiree).Select(l => l.Id)];

    /// <summary>Ce que l'agent a change dans le tableau de l'affaire ; null : plus rien.</summary>
    private EditionsGardees? SaisieDesEditions(string numero, EditionAttenteLue[] lues)
    {
        var changees = lues.Zip(Editions, (lue, e) => (Lue: lue, Change: ChangementDe(lue, e))).Where(x => x.Change is not null)
            .Select(x => new EditionGardee(x.Lue.Id, ChampsGardes.Where(c => c.Change(x.Change!) is not null)
                .ToDictionary(c => c.Code, c => new ChampEditionGarde(c.Lue(x.Lue), c.Change(x.Change!)!)))).ToArray();
        var (retirees, ajouts) = (Retraits(lues), AjoutsPresents(numero, lues));
        return changees.Length + retirees.Length + ajouts.Length == 0 ? null : new(changees, retirees, ajouts, EnvoisSansReponse.Contains(numero));
    }

    /// <summary>Depose ce que l'agent vient de changer. La demonstration n'a rien a garder.</summary>
    private void GarderEditions(string numero)
    {
        if (!EditionsDeLaBase || !EditionsLues.TryGetValue(numero, out var lues)) return;
        var saisie = SaisieDesEditions(numero, lues);
        SaisieTenue.Garder(SaisieTenue.Editions, numero, saisie);
        if (saisie is not null) return;
        RepriseEditions = null;
        EnvoisSansReponse.Remove(numero);
    }

    /// <summary>Repose ce qui est garde sur la file telle qu'elle vient d'etre lue, et dit ce qui ne se repose pas. Rien n'est redepose : ce qui
    /// n'a pas pu l'etre reste garde tant que l'agent n'a rien change.</summary>
    private void ReposerEditions(string numero)
    {
        RepriseEditions = null;
        if (SaisieTenue.Reprendre<EditionsGardees>(SaisieTenue.Editions, numero) is not var (gardee, le)) return;
        if (gardee is null) { RepriseEditions = SaisieTenue.Illisible(le); return; }
        var quoi = $"Votre saisie {SaisieTenue.Du(le)}";
        if (!EditionsLues.TryGetValue(numero, out var lues))
        {
            RepriseEditions = $"{quoi} attend : {VideEditions.TrimEnd('.')}. Elle reviendra quand les éditions se liront.";
            return;
        }
        if (gardee.Parti) EnvoisSansReponse.Add(numero);
        var phrases = new List<string>();
        var lignes = Editions.ToList();
        var pose = false;
        int Rang(int id) => Array.FindIndex(lues, l => l.Id == id);
        string Nommer(int rang) => $"« {lignes[rang].Destinataire}, {lignes[rang].NomDocument} »";
        string Partie(int id) => $"L’édition n° {id} n’est plus en attente";

        foreach (var (id, champs) in gardee.Changees)
        {
            var siens = ChampsGardes.Where(c => champs.ContainsKey(c.Code)).Select(c => (Champ: c, Garde: champs[c.Code])).ToArray();
            var rang = Rang(id);
            if (rang < 0)
            {
                phrases.Add($"{Partie(id)} : {string.Join(", ", siens.Select(x => $"{x.Champ.Libelle} « {x.Garde.Apres} »"))} non reposé.");
                continue;
            }
            var figees = Figees(lues[rang], rang).ToArray();
            foreach (var (champ, garde) in siens)
            {
                var valeur = $"{Nommer(rang)}, {champ.Libelle} « {garde.Apres} »";
                var lue = champ.Lue(lues[rang]);
                if (lue == garde.Apres) { phrases.Add($"{valeur} y est déjà."); continue; }
                if (figees.FirstOrDefault(f => f.Canal == champ.Canal && (!f.CibleSeule || champ.Cible)) is { } figee)
                {
                    phrases.Add($"{valeur} non reposé : {figee.Motif}");
                    continue;
                }
                if (lue != garde.Avant)
                    phrases.Add($"{valeur} a changé entre-temps : « {garde.Avant} » est devenu « {lue} ». Vérifiez avant d’envoyer.");
                lignes[rang] = champ.Poser(lignes[rang], garde.Apres);
                pose = true;
            }
        }
        foreach (var id in gardee.Retirees)
        {
            var rang = Rang(id);
            if (rang < 0) phrases.Add($"{Partie(id)}, vous l’aviez retirée.");
            else if (lignes[rang].NonSupprimable is { } motif) phrases.Add($"{Nommer(rang)} ne se retire plus : {motif}");
            else
            {
                lignes[rang] = lignes[rang] with { Retiree = true };
                pose = true;
            }
        }
        var ajouts = new List<AjoutEditionAttente>();
        foreach (var ajout in gardee.Ajouts)
        {
            if (DestinatairesLus.GetValueOrDefault(numero, []).FirstOrDefault(x => x.Id == ajout.Destinataire) is not { } propose)
            {
                phrases.Add($"Le destinataire que vous aviez ajouté ({ajout.Destinataire}) n’est plus proposé.");
                continue;
            }
            var dest = DestinataireDeLaFile(propose);
            var document = DocumentsLus.GetValueOrDefault(numero, []).FirstOrDefault(x => x.Code == ajout.Document);
            if (ajout.Document is { } code && document is null) { phrases.Add($"{dest.Nom} n’est pas remis : le document {code} n’est plus proposé."); continue; }
            var modele = Rang(ajout.Modele);
            if (modele < 0) { phrases.Add($"{dest.Nom} n’est pas remis : l’édition n° {ajout.Modele}, qui servait de modèle, n’est plus en attente."); continue; }
            var nouvelle = LigneAjoutee(LigneDeLaFile(lues[modele]), dest, document);
            if (AuraDeja(lignes, dest.Nom, nouvelle.NomDocument)) { phrases.Add($"{dest.Nom} a déjà ce document : « {nouvelle.NomDocument} »."); continue; }
            lignes.Add(nouvelle);
            ajouts.Add(ajout);
            pose = true;
        }
        Editions = [.. lignes];
        AjoutsEditions[numero] = [.. ajouts];
        phrases.Insert(0, gardee.Parti ? $"Un envoi est parti, sans réponse reçue : vérifiez les éditions avant d’envoyer de nouveau. {quoi} {(pose ? "est revenue." : "n’a pas été reposée.")}"
            : pose ? $"{quoi} est revenue, rien n’est envoyé." : $"{quoi} n’a pas pu être reposée.");
        RepriseEditions = string.Join(" ", phrases);
    }

    /// <summary>« Repartir à vide » : la file telle que lue, plus rien de garde. Pas pendant un envoi, dont la reponse decide.</summary>
    private void RepartirEditions()
    {
        if (DossierOuvert is not { } d || !EditionsDeLaBase || EnvoiEnCours) return;
        SaisieTenue.Garder<EditionsGardees>(SaisieTenue.Editions, d.Numero, null);
        EnvoisSansReponse.Remove(d.Numero);
        AjoutsEditions.Remove(d.Numero);
        AvisEditions = RepriseEditions = null;
        if (EditionsLues.TryGetValue(d.Numero, out var lues)) Editions = [.. lues.Select(LigneDeLaFile)];
    }

    /// <summary>Poste les changements, dit le message du serveur dans la barre et, s'ils sont enregistres, relit la file.
    /// Un refus garde les changements de l'agent, a corriger ; sans reponse, ils restent gardes comme partis.</summary>
    /// <param name="saisie">Ce que l'agent envoie, tel que garde ; null : rien de change.</param>
    private async Task EnvoyerEditionsAsync(ClientServeur serveur, string greffe, Dossier affaire, ChangementsEditionsAttente demande,
                                            EditionAttenteLue[] lues, EditionsGardees? saisie)
    {
        var envoi = await LectureEcransMain.LireAsync(serveur, greffe, "l'enregistrement des éditions", async (s, g) =>
        {
            try
            {
                return await s.EnvoyerAsync<ChangementsEditionsAttente, ResultatGeste>(RoutesEditionsAttente.EnregistrerPour(g), demande);
            }
            catch (ErreurServeur e) when (e.CodeHttp == 422 && RefusDuServeur(e.Corps) is { } refus)
            {
                return refus;
            }
        });
        var sansReponse = envoi.Mode == "erreur";
        var resultat = envoi.Valeur ?? new ResultatGeste(false, sansReponse
            ? $"Envoi non confirmé : {envoi.Message} Rouvrez l'affaire et vérifiez avant d'envoyer de nouveau." : $"Rien n'est enregistré : {envoi.Message}");
        // Ici et non sur le fil de la page : une fenetre fermee entre-temps ne laisse pas un envoi reussi revenir a corriger.
        if (resultat.Fait) SaisieTenue.Garder<EditionsGardees>(SaisieTenue.Editions, affaire.Numero, null, toutDeSuite: true);
        else if (!sansReponse && saisie is not null) SaisieTenue.Garder(SaisieTenue.Editions, affaire.Numero, saisie with { Parti = false }, toutDeSuite: true);
        Planifier(() =>
        {
            if (!sansReponse) EnvoisSansReponse.Remove(affaire.Numero);
            if (AffaireChargee?.Numero == affaire.Numero) AvisEditions = resultat.Message;
            if (resultat.Fait) EnvoisReussis++;
            else EnvoiEditions = null;
        });
        // SED-002 : apres l'enregistrement des choix -- ou sans aucune retouche, que le serveur refuse d'enregistrer (« Aucun changement ») --,
        // le moteur commun (SED-001) produit les documents qui l'attendent, comme « Valider » de RIG v2 met la file au service d'edition. Un
        // vrai refus ne produit rien et ne relit pas la file (les changements de l'agent restent a corriger).
        // fix-ok: cause mesuree (bureau cache, 18/12/2026) -- Envoyer sans retouche rendait « Aucun changement : rien n'est enregistré. » et la
        // production, accrochee a un enregistrement reussi, n'etait jamais demandee : l'edition 4454829 restait en phase C sans document.
        var sansChangement = demande.Changements.Length == 0 && (demande.Ajouts?.Length ?? 0) == 0 && (demande.Suppressions?.Length ?? 0) == 0;
        if (!resultat.Fait && !sansChangement) return;
        try
        {
            // Enregistree, la file se relit une fois : ses editions (une ligne ajoutee y est, une retiree n'y est plus) disent quoi produire ;
            // sans retouche, la file deja lue fait foi.
            var relue = resultat.Fait
                ? await LectureEcransMain.LireAsync(serveur, greffe, "les éditions en attente",
                      (s, g) => s.LireAsync<EditionsAttenteLues>(RoutesEditionsAttente.Pour(g, affaire.Numero, affaire.Siren)))
                : null;
            var produits = await ProductionALaValidation.ProduireAsync(serveur, greffe, relue is null ? lues : relue.Valeur?.Lignes ?? []);
            if (produits is not null)
            {
                Planifier(() => { if (AffaireChargee?.Numero == affaire.Numero) AvisEditions = $"{resultat.Message} {produits}"; });
                await LireFileAsync(serveur, greffe, affaire);
            }
            else if (relue is not null) Planifier(() => PoserLecture(affaire.Numero, relue));
        }
        finally { Planifier(() => EnvoiEditions = null); }
    }

    /// <summary>Le refus de RIG v2 (422) : le ResultatGeste du corps ; null s'il est illisible.</summary>
    internal static ResultatGeste? RefusDuServeur(string? corps)
    {
        if (string.IsNullOrWhiteSpace(corps)) return null;
        try { return JsonSerializer.Deserialize<ResultatGeste>(corps, new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
        catch (JsonException) { return null; }
    }

    // ================= Envoyer (barre du panneau, demandes du 03 et du 04/12/2026) =================
    // RIG v2 : la barre d'outils du tableau a « Valider » (PROC_TABLEAU_LOT3.cs, ButtonMoteurClick),
    // qui verifie le tableau (OPE_TAB_LOT3._VerifierLot2, :609-705) puis ecrit les editions dans la
    // file. ICI : la verification est reprise ; l'ecriture est celle du lot 2 pour une affaire de la
    // base (ci-dessus). Sur la demonstration, rien n'est envoye -- Envoyer le dit dans la barre au
    // lieu de faire semblant.

    /// <summary>Ce que la barre dit apres Envoyer ; efface par un changement ou une autre affaire.</summary>
    private string? AvisEditions;

    /// <summary>Le message d'Envoyer sur les editions de la demonstration.</summary>
    internal const string AvisEnvoiNonBranche =
        "Non envoyé : ces éditions sont encore des exemples, la file des éditions de la base n'est pas branchée.";

    /// <summary>Un courriel coche sans modele (OPE_TAB_LOT3.cs:657-658, sa premiere phrase) : la liste « modele » de la case le corrige.</summary>
    internal const string SansModeleCourriel = "L'envoi par courriel nécessite le type de message à envoyer : choisissez son modèle.";

    /// <summary>Une case Tribunal digital cochee sans nature de document (OPE_TAB_LOT3.cs:709-710).</summary>
    internal const string SansNatureTribunal = "L'envoi au Tribunal digital nécessite la nature du document : choisissez-la.";

    /// <summary>Pourquoi l'adresse au Tribunal digital ne se tape pas.</summary>
    internal const string CompteDuPortail = "Le compte du destinataire (SIREN ou identifiant) vient de l'annuaire du Tribunal digital, à l'envoi.";

    /// <summary>
    /// Les erreurs qui bloquent Envoyer, edition par edition, reprises d'OPE_TAB_LOT3._VerifierLot2 (RIG v2) :
    /// un courriel coche sans adresse, avec une adresse incorrecte (:645-663 ; la regle du serveur, AdresseCourriel de
    /// Contrats/Socle/EditionsAttente.cs, sur l'adresse nettoyee), ou sans modele (:651-660, <see cref="SansModeleCourriel"/>) --
    /// sur une edition lue, seulement quand on touche son courriel (case, adresse ou modele), comme le serveur : une edition lue
    /// qu'on ne change pas ne bloque pas Envoyer ; une impression cochee sans imprimante ni file differee (:680-683). En plus,
    /// le Tribunal digital coche d'un destinataire dont la fiche porte une erreur Tribunal digital (OPE_DESTINATAIRE,
    /// « Tribunal digital : erreur »).
    /// </summary>
    private EditionErreur[] ErreursEditions()
    {
        var erreurs = new List<EditionErreur>();
        EditionAttenteLue[] lues = EditionsDeLaBase && DossierOuvert is { } ouvert && EditionsLues.TryGetValue(ouvert.Numero, out var file) ? file : [];
        for (var i = 0; i < Editions.Length; i++)
        {
            // Une ligne retiree ne part pas : ses cases ne bloquent rien (TreeviewDestinataire.IsSupprimee, RIG v2).
            if (Editions[i] is not { EstGroupe: false, Retiree: false } e) continue;
            var d = e.Detail;
            if (e.EnvoiParMail)
            {
                var modele = (d?.ModeleCourriel ?? "").Trim();
                // La demonstration et une ligne ajoutee n'ont pas de lecture : leur courriel coche se juge toujours.
                var touche = i >= lues.Length || !lues[i].Courriel.Coche || lues[i].Courriel.Nature.Trim() != modele
                             || AdresseCourriel.Nettoyer(lues[i].Courriel.Cible) != AdresseCourriel.Nettoyer(d?.Courriel);
                if (AdresseCourriel.Nettoyer(d?.Courriel).Length == 0)
                    erreurs.Add(new(i, "mel", "L'envoi par courriel nécessite un courriel valide."));
                else if (AdresseCourriel.PremiereFausse(d?.Courriel) is { } faux)
                    erreurs.Add(new(i, "mel", $"Le courriel ({faux}) n'est pas correct."));
                else if (modele.Length == 0 && touche)
                    erreurs.Add(new(i, "mel", SansModeleCourriel));
            }
            if (e.Imprimer && e.Imprimante.Trim().Length == 0 && e.FileDifferee.Trim().Length == 0)
                erreurs.Add(new(i, "imp", "Imprimante incorrecte : ni imprimante ni file différée."));
            if (e.TribunalDigital && d is { ErreurTribunalDigital: { Length: > 0 } erreurTd })
                erreurs.Add(new(i, "trib", erreurTd));
            // RIG v2 (OPE_TAB_LOT3.cs:709-710) : le serveur refuserait de meme.
            else if (e.TribunalDigital && i < lues.Length && NaturesDuGreffe is not null && string.IsNullOrWhiteSpace(d?.NatureTribunalDigital))
                erreurs.Add(new(i, "trib", SansNatureTribunal));
        }
        return [.. erreurs];
    }

    /// <summary>Envoyer : refuse tant qu'une erreur reste (le bouton est deja desactive) ; pour une affaire de la base,
    /// poste ENSEMBLE les changements, les ajouts encore presents (une ligne ajoutee puis retiree ne part pas) et les
    /// editions lues retirees (EnvoyerEditionsAsync) ; sur la demonstration, dit que rien n'est envoye.</summary>
    private void ValiderEditions()
    {
        var erreurs = ErreursEditions();
        if (erreurs.Length > 0)
        {
            AvisEditions = $"{erreurs.Length} erreur{(erreurs.Length > 1 ? "s" : "")} à corriger avant d'envoyer.";
            return;
        }
        if (!EditionsDeLaBase || DossierOuvert is not { } d || FileDe(d) is not { } file)
        {
            // Un dossier du greffe pas encore lu (Pont/DossierDuGreffe.cs) n'a pas d'exemples : il dit pourquoi il n'a pas d'editions.
            AvisEditions = EditionsDeLaBase ? VideEditions : AvisEnvoiNonBranche;
            return;
        }
        if (EnvoiEditions is not null || !EditionsLues.TryGetValue(d.Numero, out var lues)) return;
        var saisie = SaisieDesEditions(d.Numero, lues);
        if (saisie is not null)
        {
            EnvoisSansReponse.Add(d.Numero);
            SaisieTenue.Garder(SaisieTenue.Editions, d.Numero, saisie with { Parti = true }, toutDeSuite: true);
        }
        EditionsModifiees[d.Numero] = Editions;
        EnvoiEditions = d.Numero;
        AvisEditions = AvisEnvoi;
        EchangeEditions = EnvoyerEditionsAsync(file.Serveur, file.Greffe, file.Affaire,
            new ChangementsEditionsAttente(file.Affaire.Numero, file.Affaire.Siren, ChangementsEditions(lues), AjoutsPresents(d.Numero, lues), Retraits(lues)),
            lues, saisie);
    }

    /// <summary>Un changement dans une case du tableau (geste « editionModifier ») : la ligne, par sa
    /// place dans le tableau ; le canal (« imp », « cof », « mel », « trib ») ; et UN changement --
    /// l'interrupteur (<paramref name="Coche"/>), la valeur saisie (<paramref name="Valeur"/> : imprimante,
    /// coffre-fort, courriel ou tribunal), pour l'impression le nombre d'exemplaires ou le mode d'envoi
    /// (<paramref name="Mode"/>, un des <see cref="ModesEnvoi"/>, plan-b3a40c25), pour le courriel le
    /// modele choisi (<paramref name="Modele"/>, un type de la liste ; vide : aucun), pour le Tribunal digital la nature du document (meme champ), qui ne touchent pas a la case.</summary>
    private sealed record GesteEdition(int Ligne, string Canal, bool? Coche = null, string? Valeur = null, int? Exemplaires = null,
                                       string? Modele = null, string? Mode = null);

    /// <summary>Les modes d'envoi postal d'une impression (LigneEdition.ModeEnvoi), tels que l'ecran les nomme : un autre est ignore.</summary>
    private static readonly string[] ModesEnvoi = ["simple", "lr", "lrar"];

    /// <summary>Le canal d'une EditionFigee qui fige le seul choix du mode d'envoi de l'impression (edition de la base, plan-b3a40c25 lot 3).</summary>
    internal const string CanalModeEnvoi = "mode";

    private void ModifierEdition(GesteEdition g)
    {
        // Une ligne retiree ne se modifie plus jusqu'a « Retablir » (l'ecran montre ses cases inertes).
        if (g.Ligne < 0 || g.Ligne >= Editions.Length || Editions[g.Ligne] is not { EstGroupe: false, Retiree: false } e) return;
        // Une edition de la file en cours d'envoi, ou une case figee, ne bouge pas (l'ecran les montre deja inertes) ; le mode d'envoi
        // d'une edition de la base non plus (CanalModeEnvoi).
        if (EnvoiEnCours) return;
        var figees = FigeesEditions();
        if (figees.FirstOrDefault(f => f.Ligne == g.Ligne && f.Canal == g.Canal) is { } figee
            && (!figee.CibleSeule || g.Valeur is not null)) return;
        if (g.Mode is not null && figees.Any(f => f.Ligne == g.Ligne && f.Canal == CanalModeEnvoi)) return;
        // Une valeur saisie decide de l'interrupteur quand il n'est pas donne : une valeur allume
        // le canal, un champ vide l'eteint (la regle de la proposition retenue).
        var coche = g.Coche ?? (g.Valeur is { } v ? v.Trim().Length > 0 : null);
        var detail = e.Detail ?? new DetailEdition(e.Destinataire, "", "", "", "", "", "", "", "", "", "", "", false, "");
        e = g.Canal switch
        {
            "imp" when g.Exemplaires is { } n => n > 0
                ? e with { Exemplaires = Math.Min(n, 99), Imprimer = true }
                : e with { Imprimer = false },
            "imp" when g.Mode is { } mode => ModesEnvoi.Contains(mode, StringComparer.Ordinal) ? e with { ModeEnvoi = mode } : e,
            "imp" => e with { Imprimer = coche ?? e.Imprimer, Imprimante = g.Valeur ?? e.Imprimante },
            "cof" => e with { CoffreFort = coche ?? e.CoffreFort, Detail = g.Valeur is null ? e.Detail : detail with { CoffreFort = g.Valeur } },
            "mel" => e with
            {
                EnvoiParMail = coche ?? e.EnvoiParMail,
                Detail = g.Valeur is null && g.Modele is null ? e.Detail
                    : detail with { Courriel = g.Valeur ?? detail.Courriel, ModeleCourriel = g.Modele?.Trim() ?? detail.ModeleCourriel },
            },
            "trib" => e with
            {
                TribunalDigital = coche ?? e.TribunalDigital,
                Detail = g.Valeur is null && g.Modele is null ? e.Detail
                    : detail with { TribunalDigital = g.Valeur ?? detail.TribunalDigital, NatureTribunalDigital = g.Modele?.Trim() ?? detail.NatureTribunalDigital },
            },
            _ => e,
        };
        RemplacerLigne(g.Ligne, e);
    }

    /// <summary>L'envoi de l'affaire ouverte est parti : son tableau ne bouge plus jusqu'a la reponse.</summary>
    private bool EnvoiEnCours => EnvoiEditions is not null && EnvoiEditions == DossierOuvert?.Numero;

    /// <summary>La ligne <paramref name="ligne"/> devient <paramref name="e"/>, retenue pour l'affaire (PoserLignes).</summary>
    private void RemplacerLigne(int ligne, LigneEdition e)
    {
        var lignes = (LigneEdition[])Editions.Clone();
        lignes[ligne] = e;
        PoserLignes(lignes);
    }

    /// <summary>Les lignes changees deviennent le tableau, sont gardees (GarderEditions ; EditionsModifiees pour la demonstration), et
    /// l'avis d'Envoyer, perime, s'efface.</summary>
    private void PoserLignes(LigneEdition[] lignes)
    {
        Editions = lignes;
        AvisEditions = null;
        if (DossierOuvert is not { } dossier) return;
        EditionsModifiees[dossier.Numero] = lignes;
        GarderEditions(dossier.Numero);
    }

    // ================= Ajouter et retirer un destinataire (plan-b3b4f134, lot 1) =================

    /// <summary>Les destinataires qu'« Ajouter un destinataire » propose (OPE_ChoixDestinataire de RIG v2) : sur la
    /// demonstration, ceux d'ArbreDemo.Destinataires ; pour une affaire de la base, ceux que la lecture de la file a rendus,
    /// dans son ordre (lot 2 du plan-b3b4f134) -- aucun avant la lecture, l'ecran n'a alors pas de bouton.</summary>
    private DestinataireEdition[] DestinatairesProposables(Dossier d)
        => !EditionsDeLaBase ? ArbreDemo.Destinataires(d.Numero, d.Objet)
         : DestinatairesLus.TryGetValue(d.Numero, out var lus) ? [.. lus.Select(DestinataireDeLaFile)] : [];

    /// <summary>Les documents que le choix du document propose en plus de ceux du tableau (OPE_ChoixEdition de RIG v2) : pour une
    /// affaire de la base, ceux de la source que la lecture de la file a rendus, dans son ordre (lot 2 du plan-b3b4f134) ; aucun sur
    /// la demonstration, dont les ajouts reprennent un document du tableau.</summary>
    private DocumentAjoutable[] DocumentsProposables(Dossier d)
        => EditionsDeLaBase && DocumentsLus.TryGetValue(d.Numero, out var lus) ? [.. lus.Select(x => new DocumentAjoutable(x.Code, x.Libelle))] : [];

    /// <summary>Un destinataire proposable de la base vu comme celui du tableau : son nom est sa designation, celle que porteront
    /// sa ligne et sa demande d'edition (DMNED_DESIGNATION_DESTINATAIRE) ; sa fiche, l'adresse, le coffre et le courriel que la
    /// nouvelle edition reprendra (IEditionSetDestinataire de RIG v2).</summary>
    private static DestinataireEdition DestinataireDeLaFile(DestinataireProposable p)
        => new(p.Id, p.Designation, p.Institutionnel,
               new DetailEdition(p.Designation, "", AdresseLue(p.BlocAdresse), "", "", "", "", p.NomCoffre, "", "", "", p.Courriel, false, ""));

    /// <summary>Le bloc adresse d'un destinataire lu en base, une ligne d'adresse par ligne : RIG v2 separe ses lignes par « | »
    /// (DMNED_BLOC_ADRESSE ; le serveur le defait de meme, EcrivainDestinatairesRedaction et CreancesPcV2), l'ecran ne coupe
    /// l'adresse que sur ses sauts de ligne (Editions.tsx, detailDestinataire et la fiche).</summary>
    // fix-ok: cause mesuree (capture lot4-homonymes\05-menu-destinataires.png, 05/12/2026) -- le bloc etait recopie tel quel,
    // le menu montrait « test|7 Avenue Maréchal Leclerc|38130 ECHIROLLES ».
    private static string AdresseLue(string bloc) => (bloc ?? "").Replace("|", "\n", StringComparison.Ordinal);

    /// <summary>Un destinataire ajoute (geste « editionAjouterDestinataire ») : son identifiant parmi les destinataires
    /// proposables, et le document qu'il recevra (le NomDocument d'une edition du tableau) ; ou, avec <paramref name="Code"/>,
    /// un des DocumentsProposables (DocumentAjoutable.Code), <paramref name="Document"/> etant alors son libelle.</summary>
    private sealed record GesteAjoutDestinataire(string Destinataire, string Document, string? Code = null);

    /// <summary>Une ligne du tableau par sa place, groupes compris (gestes « editionSupprimer » et « editionRetablir »).</summary>
    private sealed record GesteLigneEdition(int Ligne);

    /// <summary>
    /// Ajoute une ligne en fin de tableau, marquee Nouvelle : la nouvelle edition est faite sur la premiere edition du
    /// document choisi (RIG v2, FormChoixDestinataire_ShowModalClosed : IEditionNouvelleEdition puis IEditionSetDestinataire),
    /// dont elle garde le document et les reglages d'impression ; elle prend la fiche du destinataire, sans agrafage
    /// (DMNED_AGRAFAGE &amp;= memeDestinataire), sans courriel ni Tribunal digital (remis a zero pour un autre destinataire),
    /// et au coffre seulement si l'edition y allait et que le destinataire a un coffre. Refuse : un destinataire inconnu, un
    /// document absent du tableau (ou dont toutes les lignes sont retirees), un destinataire qui a deja ce document
    /// (« editionsIgnorees » de RIG v2), un envoi en cours. Pour une affaire de la base, le modele est une edition LUE (une ligne
    /// ajoutee n'existe pas encore en base) : celle du document, dont la nouvelle est la copie (AjoutEditionAttente.Document nul) ;
    /// a defaut, pour un document de la lecture (Code), la premiere edition lue encore active, et le code du document part avec
    /// l'ajout (RIG v2, « Ajout d'éditions » : l'edition du parametre d'edition, jamais au coffre ; le serveur verifie qu'il est de
    /// la source du modele) ; pour un document que seule une ligne ajoutee porte, le modele et le code de cet ajout (deux documents
    /// lus peuvent avoir le meme libelle : « … » et sa variante _DEMAT). Le doublon se juge au libelle, comme RIG v2
    /// (_IsEditionDejaAjoutee) et le serveur. L'ajout est retenu dans
    /// AjoutsEditions jusqu'a Envoyer. Refuse aussi : un code que la lecture n'a pas rendu.
    /// </summary>
    private void AjouterDestinataireEdition(GesteAjoutDestinataire g)
    {
        if (DossierOuvert is not { } d || EnvoiEnCours) return;
        if (DestinatairesProposables(d).FirstOrDefault(x => x.Id == g.Destinataire) is not { } dest) return;
        var actives = Enumerable.Range(0, Editions.Length).Where(i => Editions[i] is { EstGroupe: false, Retiree: false }).ToArray();
        int rang;
        DocumentProposable? document = null;
        if (!EditionsDeLaBase)
        {
            if (g.Code is not null || !actives.Any(i => Editions[i].NomDocument == g.Document)) return;
            rang = actives.First(i => Editions[i].NomDocument == g.Document);
        }
        else
        {
            if (!EditionsLues.TryGetValue(d.Numero, out var lues)) return;
            var lue = actives.Where(i => i < lues.Length).ToArray();
            var code = g.Code;
            if (code is null && lue.Any(i => Editions[i].NomDocument == g.Document)) rang = lue.First(i => Editions[i].NomDocument == g.Document);
            else if (code is null)
            {
                // Un document que seule une ligne AJOUTEE porte : la nouvelle reprend l'ajout de cette ligne, son modele et son code.
                // fix-ok: cause mesuree (PlanTravailCheck F3, 05/12/2026) -- retrouve par son libelle, il prenait le premier homonyme lu :
                // la variante CERT_INSC_DEMAT choisie pour l'une partait en CERT_INSC pour l'autre, sans rien dire.
                var ajoutes = AjoutsEditions.GetValueOrDefault(d.Numero, []);
                var k = actives.Where(i => i >= lues.Length && Editions[i].NomDocument == g.Document).Select(i => i - lues.Length)
                               .DefaultIfEmpty(-1).First();
                if (k < 0 || k >= ajoutes.Length) return;
                rang = Array.FindIndex(lues, l => l.Id == ajoutes[k].Modele);
                if (rang < 0) return;
                code = ajoutes[k].Document;
            }
            else if (lue.Length > 0) rang = lue[0];
            else return;
            if (code is not null && (document = DocumentsLus.GetValueOrDefault(d.Numero, []).FirstOrDefault(x => x.Code == code)) is null) return;
        }
        var nomDocument = document?.Libelle ?? Editions[rang].NomDocument;
        if (AuraDeja(Editions, dest.Nom, nomDocument)) return;
        if (EditionsDeLaBase)
            AjoutsEditions[d.Numero] = [.. AjoutsEditions.GetValueOrDefault(d.Numero, []),
                                        new AjoutEditionAttente(dest.Id, EditionsLues[d.Numero][rang].Id, document?.Code)];
        PoserLignes([.. Editions, LigneAjoutee(EditionsDeLaBase ? LigneDeLaFile(EditionsLues[d.Numero][rang]) : Editions[rang], dest, document)]);
    }

    /// <summary>Le destinataire recevra deja ce document (_IsEditionDejaAjoutee de RIG v2) : meme libelle, sur une ligne non retiree.</summary>
    private static bool AuraDeja(IEnumerable<LigneEdition> lignes, string destinataire, string document)
        => lignes.Any(e => e is { EstGroupe: false, Retiree: false } && e.Destinataire == destinataire
                           && string.Equals(e.NomDocument.Trim(), document.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>La ligne d'un ajout, faite sur <paramref name="modele"/> : les regles d'AjouterDestinataireEdition. Pour la base, le modele est
    /// l'edition telle que LUE : le serveur la copie avant les changements du meme envoi (EcrivainEditionsAttente.JouerAsync).</summary>
    private static LigneEdition LigneAjoutee(LigneEdition modele, DestinataireEdition dest, DocumentProposable? document)
        => modele with
        {
            Destinataire = dest.Nom, NomDocument = document?.Libelle ?? modele.NomDocument, Detail = dest.Detail, Agrafage = false, EnvoiParMail = false,
            TribunalDigital = false, CoffreFort = document is null && modele.CoffreFort && dest.Detail.CoffreFort.Trim().Length > 0,
            // Une edition a creer : rien en base encore, donc aucun document (le modele garde le sien).
            Nouvelle = true, Retiree = false, NonSupprimable = null, IdEdition = null,
        };

    /// <summary>Retire (<paramref name="retiree"/>) ou retablit une ligne : elle reste a sa place, barree, jusqu'a Envoyer
    /// (TreeviewEditions.cs : « Supprimer le destinataire » pose IsSupprimee, « Restaurer l'edition supprimee » l'enleve).
    /// Une ligne que RIG v2 refuse de supprimer (NonSupprimable) ne se retire pas ; un groupe, une ligne hors du tableau
    /// ou un envoi en cours ne changent rien.</summary>
    private void RetirerEdition(GesteLigneEdition g, bool retiree)
    {
        if (g.Ligne < 0 || g.Ligne >= Editions.Length || Editions[g.Ligne] is not { EstGroupe: false } e || e.Retiree == retiree) return;
        if (EnvoiEnCours || (retiree && e.NonSupprimable is not null)) return;
        RemplacerLigne(g.Ligne, e with { Retiree = retiree });
    }
}

/// <summary>Un document qu'on peut envoyer a un destinataire ajoute, lu dans la base (DocumentProposable du serveur) : son code,
/// que l'ajout porte (AjoutEditionAttente.Document), et son libelle, celui que la ligne montrera.</summary>
public sealed record DocumentAjoutable(string Code, string Libelle);

/// <summary>Une erreur du tableau des editions qui bloque Envoyer : la ligne (sa place dans le tableau, groupes
/// compris), le canal en faute (« imp », « cof », « mel », « trib ») et le message de RIG v2.</summary>
public sealed record EditionErreur(int Ligne, string Canal, string Message);

/// <summary>Une case du tableau qu'on ne peut plus changer, sur une edition lue dans la file de la base : la ligne, le
/// canal (« imp », « cof », « mel », « trib » ; « mode » : le seul choix Simple · LR · LRAR de l'impression, SessionPlanTravail.CanalModeEnvoi),
/// <paramref name="CibleSeule"/> quand seule sa cible est figee (l'imprimante d'une edition deja groupee : la case et les exemplaires restent
/// libres), et pourquoi.</summary>
public sealed record EditionFigee(int Ligne, string Canal, bool CibleSeule, string Motif);

/// <summary>Ce que les champs du tableau des editions suggerent pendant la saisie, une liste par canal (« imp », « cof », « mel »,
/// « trib ») : la liste du champ (web/src/plan/Editions.tsx), filtree par ce qu'on y tape ; le <paramref name="Catalogue"/> que son
/// bouton « Ajouter » ouvre ; et les <paramref name="Modeles"/> de courriel du greffe (la valeur : le type ; le detail : son libelle),
/// la liste « modele » de la case Courriel ; les <paramref name="Natures"/> de document du Tribunal digital, la liste « nature » de la sienne.</summary>
public sealed record SuggestionsEditions(string[] Imp, string[] Cof, string[] Mel, string[] Trib, CatalogueEditions Catalogue,
                                         EntreeCatalogue[] Modeles, EntreeCatalogue[]? Natures = null);

/// <summary>Ce que le greffe connait, dans le menu du bouton « Ajouter » en bas de la liste d'un champ : ses imprimantes et ses
/// coffres-forts. Un canal sans catalogue (courriel, Tribunal digital) n'a pas de bouton.</summary>
public sealed record CatalogueEditions(EntreeCatalogue[] Imp, EntreeCatalogue[] Cof);

/// <summary>Une entree du menu « Ajouter » : la valeur qu'elle met dans le champ, et ce qui aide a la reconnaitre (les titulaires d'un
/// coffre-fort ; vide pour une imprimante) ; le titre de son <paramref name="Groupe"/> (« Imprimantes du greffe », « Installées sur ce
/// poste » ; null sans groupe) ; et, quand elle ne se choisit pas, pourquoi (<paramref name="Ecart"/>, montre en rouge).</summary>
public sealed record EntreeCatalogue(string Valeur, string Detail, string? Groupe = null, string? Ecart = null);

// ================= LA PRODUCTION A LA VALIDATION (SED-002, lot 1 du plan-78e3a1ea, 18/12/2026) =================
// RIG v2 : « Valider » du tableau des editions (PROC_TABLEAU_LOT3) ecrit les editions choisies -- document, destinataire, canaux -- dans
// la file, et le service d'edition en produit les documents (extraction C, fusion I : RigEditionLot2). ICI : « Envoyer » enregistre les
// choix (SessionPlanTravail.EnvoyerEditionsAsync), puis demande au moteur commun (POST RoutesEditions.Produire,
// Serveur/Socle/Editions/MoteurEditions.cs) les documents des editions de l'affaire qui attendent d'etre produites ; la barre dit combien
// sont produits et, sinon, pourquoi (le motif de chaque edition, celui de RIG v2). Publique pour son banc (tests/EditionsMoteurCheck).
// fix-ok: pas un correctif -- la production a la validation (SED-002), ecrite en trois pas (branchement, aide, extraction pour le banc).
public static class ProductionALaValidation
{
    /// <summary>Les phases d'une edition dont le document est a produire : a extraire, a fusionner, et leurs erreurs (le service d'edition de
    /// RIG v2 ne prend qu'elles).</summary>
    public static readonly string[] PhasesAProduire = ["C", "I", "CZ", "IZ", "GZ"];

    /// <summary>La reponse d'un serveur qui n'a pas la route de production (404).</summary>
    private static readonly ResultatGeste RouteAbsente = new(false, "");

    /// <summary>Les editions lues a produire : pas en cours de traitement, dans une phase de <see cref="PhasesAProduire"/>.</summary>
    public static int[] AProduire(IEnumerable<EditionAttenteLue> lues)
        => [.. lues.Where(l => !l.EnCours && PhasesAProduire.Contains(l.Phase.Trim(), StringComparer.OrdinalIgnoreCase)).Select(l => l.Id)];

    /// <summary>Fait produire les documents des editions <paramref name="lues"/> qui l'attendent ; rend ce que la barre en dit (null : rien a
    /// produire).</summary>
    public static async Task<string?> ProduireAsync(ClientServeur serveur, string greffe, IEnumerable<EditionAttenteLue> lues)
    {
        var ids = AProduire(lues);
        if (ids.Length == 0) return null;
        var production = await LectureEcransMain.LireAsync(serveur, greffe, "la production des documents", async (s, g) =>
        {
            try { return await s.EnvoyerAsync<DemandeProduction, ResultatGeste>(RoutesEditions.ProduirePour(g), new DemandeProduction(ids),
                                                                                delai: ClientServeur.DelaiDuGeste(ids.Length)); }
            catch (ErreurServeur e) when (e.CodeHttp == 422 && SessionPlanTravail.RefusDuServeur(e.Corps) is { } refus) { return refus; }
            // Un serveur d'avant ce lot n'a pas la route : il ne produit rien, comme avant -- Envoyer garde son seul message.
            catch (ErreurServeur e) when (e.CodeHttp == 404) { return RouteAbsente; }
        });
        if (ReferenceEquals(production.Valeur, RouteAbsente)) return null;
        if (production.Valeur is not { } r) return $"Documents non produits : {production.Message}";
        var motifs = string.Join(" ", r.Erreurs.Select(x => x.Message.TrimEnd('.') + "."));
        return r.Fait ? (r.Erreurs.Length == 0 ? r.Message : $"{r.Message} {motifs}")
                      : $"Aucun document produit : {(motifs.Length > 0 ? motifs : r.Message)}";
    }
}
