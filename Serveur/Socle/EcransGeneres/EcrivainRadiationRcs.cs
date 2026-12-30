using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

internal sealed partial class EcrivainModificationRcs
{
    /// <summary>
    /// « Radiation d'une entreprise » (PROC_RADIATION) : « Valider la radiation » demandée par l'entreprise -- les processus RA1 (commerçant), RB1 (société
    /// commerciale), RB2 (son immatriculation secondaire), RD1 (société civile) et RADAC (agent commercial) de RIG v2 --, sa réclamation, sa mise en attente
    /// et son refus. Lot 9 du plan-9ec7f16d, 23/12/2026. La demande, l'arrivée, les actes, la facture et la décision sont ceux d'une modification
    /// (EcrivainModificationRcs.cs, même moteur VB6, mêmes étapes) ; ici, ce qui en diffère.
    ///
    /// SOURCE (ancien RIG) : MODELE_PROCESSUS 1276, 1284, 1285, 1289 et 1279 (étapes E_RCS, 1GDMN1, 1CLIENTN, 2RRZBC, 2RDAS, 2RACT, ETB_PCPEC, 2RMOB_1, 4R1, 4RBOD, RCSRAPMP), et
    /// ce que leurs 3 658 validations ont écrit dans RIG_DEV depuis 2025 :
    ///   - L'ÉVÈNEMENT : RADI (RA1), RAC (RADAC), RAPM clôture de liquidation, RTUPA transmission universelle du patrimoine et RAFU fusion (RB1, RD1), RAPM2 (RB2) ;
    ///     sa mention porte son code, sauf RAC -> RADI ;
    ///   - LE DOSSIER : état 5, radié le jour, trois dates de mise à jour ; cessé à la date d'effet s'il ne l'était pas (RADI, RAC, RAPM, RAPM2), ou à celle que l'agent
    ///     saisit (RTUPA, RAFU) ;
    ///   - L'ÉTABLISSEMENT : tous ceux encore ouverts d'une société (EPM, EC), d'un agent commercial (APA) ou d'une secondaire (ESM, EC) sont fermés, pas supprimés ;
    ///     celui d'un commerçant reste (1 572 sur 1 590) ; le siège reste, sauf d'une fusion (RAFU : 110 fermés sur 110) ;
    ///   - L'INSCRIPTION : type R, série RC6 pour un agent commercial ; rien ne part à l'INPI, qui l'a envoyée ;
    ///   - LE DÉPÔT D'ACTES (certificat, article 52) : quand l'évènement en est l'objet et que des actes sont saisis (RAPM, RAFU) ;
    ///   - L'ANNONCE BODACC : B0010 (RADI) ou B0020 (RAPM, RTUPA, RAFU), tarif 0 ; ni un agent commercial ni une secondaire ;
    ///   - LA FACTURE : 21-RCRPM (société), avec 21-47 et 21-49 pour une secondaire ; 21-61, 21-63 x 5 et 803 pour un agent commercial ; un commerçant et une
    ///     transmission universelle (RTUPA) sont gratuits, sauf après une réclamation (51 des 57 RA1 et 48 des 63 RTUPA facturées), ou si l'agent saisit des articles ;
    ///   - LES ÉDITIONS, différées : la lettre d'envoi, la facture, l'extrait et le certificat de dépôt ; tout de suite, la notification au greffe du siège
    ///     (ANOTIF_1_IMP : 139 RB2 sur 146).
    /// NON REPRIS : la liasse CFE d'un passage du guichet (nommé au message) ; la cessation d'une secondaire sans radiation (CESM2 : 8 des 146 RB2 depuis 2025, facturée et
    /// annoncée comme une modification) n'est pas un motif offert.
    /// </summary>
    internal sealed class Radiation : IEcrivainEcran
    {
        public string Procedure => "PROC_RADIATION";
        public string Ecran => "Radiation d'une entreprise";
        public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

        /// <summary>Ce que radie chaque processus : le type du dossier, son nom, son évènement par défaut, l'état de son action.</summary>
        internal static readonly IReadOnlyDictionary<string, (string Type, string Libelle, string[] Evenements, string EtatAction)> Processus =
            new Dictionary<string, (string, string, string[], string)>(StringComparer.Ordinal)
            {
                ["RA1"] = ("A1", "un commerçant", ["RADI"], "1"), ["RB1"] = ("B1", "une société commerciale", ["RAPM", "RTUPA", "RAFU"], "1"), ["RD1"] = ("D1", "une société civile", ["RAPM", "RTUPA", "RAFU"], "1"),
                ["RB2"] = ("B2", "l'immatriculation secondaire d'une société", ["RAPM2"], "2"), ["RADAC"] = ("AC", "un agent commercial", ["RAC"], "2"),
                // Lot 11 du plan-30d57fd7, 30/12/2026 (RIG_DEV, 34 validées depuis 2022) : un groupement suit une société, une secondaire suit RB2 ; un commerçant secondaire (RADI2) se facture et se
                // notifie comme elle, sans annonce ; un EIRL est gratuit et ne paraît pas au BODACC.
                ["RC1"] = ("C1", "un groupement", ["RAPM", "RTUPA", "RAFU"], "1"), ["RC2"] = ("C2", "l'immatriculation secondaire d'un groupement", ["RAPM2"], "2"), ["RD2"] = ("D2", "l'immatriculation secondaire d'une société civile", ["RAPM2"], "2"),
                ["RA2"] = ("A2", "l'immatriculation secondaire d'un commerçant", ["RADI2"], "2"), ["RI1"] = ("I1", "un entrepreneur individuel à responsabilité limitée", ["RADI"], "1"),
            };

        /// <summary>Le dossier principal d'une société ou d'un groupement ; l'immatriculation secondaire, de qui que ce soit ; une personne.</summary>
        internal static bool EstPrincipale(string code) => code is "RB1" or "RD1" or "RC1";
        internal static bool EstSecondaire(string code) => code is "RB2" or "RD2" or "RC2" or "RA2";
        internal static bool EstPersonne(string code) => code is "RA1" or "RI1" or "RA2" or "RADAC";

        // Les étapes et champs du descripteur (Pont/EcransGeneres/Radiations.cs), au mot près.
        internal const string EtapeRadiation = "Radiation", ChampMotif = "Motif", ChampCessation = "Date de cessation d'activité", ChampAssemblee = "Date de l'assemblée",
                              ChampFinSalaries = "Fin de l'emploi de salariés", ChampTexte = "Texte de la mention";

        /// <summary>La case de la notification à un autre greffe, à l'étape « Éditions ».</summary>
        internal const string ChampNotifie = "Notification à un autre greffe";

        private static readonly HashSet<string> Lues =
        [
            .. new[] { ChampDemande, ChampArrivee }.Select(c => GesteEcran.Cle(EtapeDemande, c)), GesteEcran.Cle(EtapeDossier, ChampGestion),
            .. new[] { ChampMotif, ChampEffet, ChampCessation, ChampAssemblee, ChampFinSalaries, ChampDevenir, ChampTexte }.Select(c => GesteEcran.Cle(EtapeRadiation, c)),
            GesteEcran.Cle(EtapeActes, ChampActes), .. Facturation.Select(c => GesteEcran.Cle(FacturationV2.Etape, c)),
            .. EditionsRcsV2.Saisies([SansLettre, SansFacture, SansKbis, SansCertificat, SansBodacc, ChampNotifie]), .. ReclamationRefusV2.Saisies,
            GesteEcran.Cle(EtapeReclamation, ChampLettreRefus), GesteEcran.Cle(EtapeReclamation, EcrivainImmatriculation.ChampCopieCfe),
        ];

        public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
        {
            string S(string etape, string champ) => Saisi(geste, etape, champ);
            if (geste.Demande.Valeurs.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Value) && !Lues.Contains(v.Key)) is { Key: { } nonLue })
                return IssueGeste.Refuser($"« {nonLue} » n'est pas lu par « Valider la radiation » de la V3 : la radiation l'ignorerait, rien n'est enregistré.");
            var numeroDemande = S(EtapeDemande, ChampDemande);
            if (numeroDemande.Length == 0) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDemande, ChampDemande, Obligatoire($"{EtapeDemande} › {ChampDemande}")));
            var (demande, refusDemande) = await DemandeAsync(geste, numeroDemande, ct, radiation: true);
            if (demande is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDemande, ChampDemande, refusDemande!));
            var (dossier, refusDossier) = await DossierAsync(geste, demande, S(EtapeDossier, ChampGestion), ct);
            if (dossier is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDossier, ChampGestion, refusDossier!));
            if (ReclamationRefusV2.Decision(geste).Length > 0) return await DeciderAsync(geste, demande, dossier, ct);

            var (jour, gestion) = (geste.Maintenant.Date, FormeLigne.NumeroGestion(dossier.Gestion));
            var erreurs = new List<ChampEnErreur>();
            void Rouge(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));
            DateTime? Jour(string etape, string champ, bool requis = false)
            {
                var texte = S(etape, champ);
                if (texte.Length == 0) { if (requis) Rouge(etape, champ, Obligatoire($"{etape} › {champ}")); return null; }
                if (Date(texte) is not { } d) { Rouge(etape, champ, $"« {etape} › {champ} » : date illisible ({texte})."); return null; }
                if (d.Date > jour) Rouge(etape, champ, $"« {champ} » doit être antérieure ou égale à la date du jour.");
                return d.Date;
            }
            if (new[] { ChampLettreRefus, ReclamationRefusV2.ChampCodeMotif, ReclamationRefusV2.ChampMotif, EcrivainImmatriculation.ChampCopieCfe }.FirstOrDefault(c => S(EtapeReclamation, c) is { Length: > 0 } v && v != "false") is { } sansDecision)
                Rouge(EtapeReclamation, sansDecision, "Ce champ ne sert qu'à une réclamation, une mise en attente ou un refus : choisissez la décision, ou videz-le pour valider la radiation.");
            // La réponse à une réclamation : sa date de réception (comme une modification).
            var enAttente = demande.Etat is "N" or "W" ? await ReclamationRefusV2.EvenementAsync(geste, demande.Id, TypeEvenementAttendu, ct) : null;
            var reception = Jour(EtapeReclamation, ReclamationRefusV2.ChampDateReception, requis: enAttente is not null);
            if (reception is not null && enAttente is null)
                Rouge(EtapeReclamation, ReclamationRefusV2.ChampDateReception, "La demande n'est ni en réclamation ni en attente : la date de réception ne sert qu'à la réponse à une réclamation.");

            var arrivee = Jour(EtapeDemande, ChampArrivee) ?? demande.Creation?.Date ?? jour;
            var regle = Processus[demande.Code];
            var code = S(EtapeRadiation, ChampMotif).Split(' ', 2)[0];
            if (code.Length == 0 && regle.Evenements.Length == 1) code = regle.Evenements[0];
            if (code.Length == 0) Rouge(EtapeRadiation, ChampMotif, Obligatoire($"{EtapeRadiation} › {ChampMotif}"));
            else if (!regle.Evenements.Contains(code)) Rouge(EtapeRadiation, ChampMotif, $"« {code} » n'est pas un motif d'une {demande.Code} : {string.Join(", ", regle.Evenements)}.");
            var effet = Jour(EtapeRadiation, ChampEffet, requis: true);
            var (cessation, assemblee, finSalaries) = (Jour(EtapeRadiation, ChampCessation), Jour(EtapeRadiation, ChampAssemblee), Jour(EtapeRadiation, ChampFinSalaries));
            var devenir = S(EtapeRadiation, ChampDevenir) is { Length: > 0 } saisi ? Devenirs.FirstOrDefault(d => d.Libelle == saisi).Code : "F";
            if (devenir is null) Rouge(EtapeRadiation, ChampDevenir, $"« {S(EtapeRadiation, ChampDevenir)} » : choisissez {string.Join(", ", Devenirs.Select(d => d.Libelle))}.");
            DateTime? dejaCesse = null;
            await using (var r = await geste.LireAsync("SELECT DateRadiation, DateCessation FROM rcs.Dossier WHERE Id = @d", ct, new SqlParameter("@d", dossier.Id)))
                if (await r.ReadAsync(ct))
                {
                    if (FormeLigne.DateDe(r, "DateRadiation") is { } radie) Rouge(EtapeDossier, ChampGestion, $"Le dossier {gestion} est déjà radié, depuis le {radie:dd/MM/yyyy}.");
                    dejaCesse = FormeLigne.DateDe(r, "DateCessation");
                }

            var actes = new List<(string Piece, DateTime? Date, string Description, TypePiece Type)>();
            foreach (var l in ListeSaisie.Lire(S(EtapeActes, ChampActes), EtapeActes, ChampActes, erreurs))
            {
                var piece = l[ColonnePiece].ToUpperInvariant();
                var dateActe = l[ColonneDateActe].Length == 0 ? null : ListeSaisie.Date(l[ColonneDateActe]);
                if (piece.Length == 0 || await TypePieceAsync(geste, piece, ct) is not { } type) Rouge(EtapeActes, ChampActes, $"Ligne {l.Rang} : « {piece} » n'est pas une pièce du greffe (ABREGE_PIECE).");
                else if (l[ColonneDateActe].Length > 0 && (dateActe is null || dateActe > jour)) Rouge(EtapeActes, ChampActes, $"Ligne {l.Rang} : « {l[ColonneDateActe]} » n'est pas une date d'acte (jj/mm/aaaa) antérieure ou égale à la date du jour.");
                else actes.Add((piece, dateActe, dateActe is { } da ? $"{type.Libelle} du {da:dd/MM/yyyy}" : type.Libelle, type));
            }
            var reclamee = demande.Etat == "N" && enAttente is not null;
            // Un agent commercial radié après une réclamation garde son action à l'état 1 : 40 sur 41 depuis 2024, contre 7 des 399 radiés sans réclamation (RIG_DEV, lot 34 du plan-9ec7f16d).
            var etatAction = demande.Code == "RADAC" && reclamee ? "1" : regle.EtatAction;
            // La notification au greffe où la société garde un établissement (ANOTIF_1_IMP, l'article 49) : 4 des 40 RB1 tirées au sort (lot 23) ; elle fait facturer une transmission universelle (6785001).
            var notifie = Coche(S(EditionsRcsV2.Etape, ChampNotifie));
            if (notifie && !EstPrincipale(demande.Code)) Rouge(EditionsRcsV2.Etape, ChampNotifie, "Seule la radiation d'une société se notifie à un autre greffe par cette case ; celle d'un établissement secondaire l'est d'office.");
            var facturee = !(demande.Code is "RA1" or "RI1" || code == "RTUPA") || notifie || reclamee || S(FacturationV2.Etape, FacturationV2.ChampArticles).Length > 0;
            if (facturee && S(FacturationV2.Etape, FacturationV2.ChampClient).Length == 0)
                Rouge(FacturationV2.Etape, FacturationV2.ChampClient, "Le client à facturer est obligatoire (son abrégé, l'étape « Sélection du client » de RIG v2).");
            if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

            var (developpe, objetDepot) = await CodeEvenementAsync(geste, code, ct);
            if (developpe is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeRadiation, ChampMotif, $"L'événement RCS « {code} » n'existe pas dans la base du greffe (CODE_EVENEMENT_RCS) : rien n'est enregistré."));
            var depotActes = actes.Count > 0 && EstPrincipale(demande.Code);
            if (actes.Count > 0 && !(depotActes && objetDepot))
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeActes, ChampActes, $"Une {demande.Code} de motif {code} n'a pas de dépôt où porter ces actes : videz la liste."));
            depotActes = actes.Count > 0;

            // Le texte de la mention : saisi, ou celui du code ; la fusion nomme l'absorbante, que RIG v2 lit de la saisie : à compléter.
            var codeMention = code == "RAC" ? "RADI" : code;
            var cesse = cessation ?? (code is "RTUPA" or "RAFU" ? null : effet);
            assemblee ??= actes.Where(a => a.Piece.StartsWith("AG", StringComparison.Ordinal) || a.Piece.StartsWith("DAS", StringComparison.Ordinal)).Select(a => a.Date).FirstOrDefault(d => d is not null);
            var texte = S(EtapeRadiation, ChampTexte);
            if (texte.Length == 0)
            {
                texte = (await EcrivainImmatriculation.TexteMentionAsync(geste, codeMention, ct) ?? "").Replace("[DATE_RADIATION]", $"{jour:dd/MM/yyyy}", StringComparison.Ordinal)
                    .Replace("[DATE_CESSATION]", $"{cesse ?? dejaCesse:dd/MM/yyyy}", StringComparison.Ordinal).Replace("[DATE_EFFET]", $"{effet:dd/MM/yyyy}", StringComparison.Ordinal)
                    .Replace("[DATE_AG]", assemblee is null ? "" : $" en date du {assemblee:dd/MM/yyyy}", StringComparison.Ordinal);
                if (texte.Length == 0 || texte.Contains('['))
                    return new IssueGeste.Refus($"Le texte de la mention « {codeMention} » est à compléter : il est posé dans le champ, complétez-le puis validez.")
                    {
                        Erreurs = [IssueGeste.Champ(EtapeRadiation, ChampTexte, "Complétez ce texte (ce qui est entre crochets).")],
                        Propositions = new Dictionary<string, string> { [GesteEcran.Cle(EtapeRadiation, ChampTexte)] = texte },
                    };
                geste.Proposer(EtapeRadiation, ChampTexte, texte);
            }

            // L'annonce BODACC (4RBOD) : celle de l'évènement, d'une personne physique ou morale.
            var physique = demande.Code is "RA1" or "RI1" or "RA2";
            BodaccV2.Annonce? annonce = null;
            BodaccV2.Commercant? commercant = null;
            if ((demande.Code == "RA1" || EstPrincipale(demande.Code)) && !Coche(S(EditionsRcsV2.Etape, SansBodacc)))
            {
                (annonce, var refusBodacc) = physique ? await BodaccV2.EvenementAsync(geste, code, ct, personnePhysique: true) : await BodaccV2.PreparerAsync(geste, dossier.Entite, code, ct);
                if (annonce is null) return IssueGeste.Refuser(IssueGeste.Champ(EditionsRcsV2.Etape, SansBodacc, refusBodacc!));
                if (physique)
                {
                    commercant = await CommercantAsync(geste, dossier.Id, ct);
                    annonce = annonce with { Etat = await AvecSirenAsync(geste, dossier.Id, ct) ? BodaccV2.AEnvoyer : BodaccV2.AttenteSiren, StatutRcs = "A", CodeGreffe = await BodaccV2.CodeGreffeAsync(geste, ct) };
                }
            }

            FacturationV2.Preparation? facturation = null;
            if (facturee)
            {
                // Le commentaire du premier article nomme la personne, avec sa civilité (« MR JULLIN Kilian Gaston »), ou la société.
                var nomme = EstPersonne(demande.Code) ? await NommeAsync(geste, dossier.Id, ct) ?? dossier.Denomination : dossier.Denomination;
                List<FacturationV2.ArticleDemande> articles = demande.Code switch
                {
                    "RA1" or "RI1" => [new("21-RCRPP", 1, nomme)],
                    "RA2" => [new("21-RCRPP", 1, nomme), new("21-46", 1), new("21-48", 1)],
                    "RADAC" => [new("21-61", 1, nomme), new("21-63", 5), new("803", 1)],
                    "RB2" or "RD2" or "RC2" => [new("21-RCRPM", 1, nomme), new("21-47", 1), new("21-49", 1)],
                    _ => depotActes ? [new("21-RCRPM", 1, nomme), new("21-52", 1)] : [new("21-RCRPM", 1, nomme)],
                };
                if (notifie) articles.Add(new("21-49", 1));
                if (reclamee) articles.AddRange(EcrivainImmatriculation.FraisReclamations(await EcrivainImmatriculation.NombreReclamationsAsync(geste, enAttente!.Value, ct)));
                var (preparee, refusFacturation) = await FacturationV2.PreparerAsync(geste, dossier.Entite, demande.Code, articles, arrivee, demande.Inpi, ct);
                if (preparee is null) return refusFacturation!;
                facturation = preparee;
            }

            // ------------------------------------------------ LES ÉCRITURES (4R1, 9VAL_RCS)
            var (numArrivee, r1) = demande.IdAction is { } recue ? (await NumeroArriveeAsync(geste, recue, ct), null) : await NumeroAsync(geste, "RA1", arrivee.Year, ct);
            if (numArrivee is null) return IssueGeste.Refuser(r1 ?? $"L'action du registre de la demande {demande.Numero} est introuvable.");
            var (chrono, r2) = await NumeroAsync(geste, FormaliteOfficeV2.TypeNumeroMetier(dossier.TypeRcs), jour.Year, ct);
            if (chrono is null) return IssueGeste.Refuser(r2!);
            string? numDepot = null;
            int? idDepot = null;
            if (depotActes)
            {
                (numDepot, var r3) = await NumeroAsync(geste, "RD1", jour.Year, ct);
                if (numDepot is null) return IssueGeste.Refuser(r3!);
                idDepot = await InsererAsync(geste, "rcs.Depot", "Id", new Dictionary<string, object?>
                {
                    ["NumeroDepot"] = numDepot, ["DateDepot"] = jour, ["CategorieDepot"] = "A", ["EstSaisieSimplifiee"] = true, ["EstEnvoyeInpi"] = demande.Inpi, ["EstGratuit"] = false, ["EstSansBodacc"] = false,
                }, ct);
                for (var i = 0; i < actes.Count; i++)
                    await InsererAsync(geste, "rcs.ActeDepose", "Id", new Dictionary<string, object?>
                    {
                        ["IdDepot"] = idDepot, ["Ordre"] = i + 1, ["TypeActe"] = actes[i].Piece, ["Nombre"] = "1", ["DateActe"] = actes[i].Date, ["Description"] = actes[i].Description, ["FormePiece"] = actes[i].Type.Forme, ["NatureActe"] = actes[i].Type.Nature, ["EstCommandable"] = true,
                    }, ct);
            }
            var idInscription = await geste.InsererAsync("rcs.InscriptionRegistre", "Id", Present(await EditionsV2.ColonnesAsync(geste, "rcs.InscriptionRegistre", ct), new Dictionary<string, object?>
            {
                ["NumeroChrono"] = chrono, ["TypeInscription"] = "R", ["DateFormalite"] = geste.Maintenant, ["EstEnvoyeeInpi"] = demande.Inpi, ["EtatInpi"] = "0",
            }), ct);
            int idAction;
            if (demande.IdAction is { } existante)
            {
                idAction = existante;
                await geste.EcrireAsync("UPDATE rcs.Action SET IdDossier = @dossier, IdDepot = @depot, IdInscriptionRegistre = @inscription, EtatAction = @etat WHERE Id = @id", ct, new SqlParameter("@dossier", dossier.Id),
                    new SqlParameter("@depot", (object?)idDepot ?? DBNull.Value), new SqlParameter("@inscription", idInscription), new SqlParameter("@etat", etatAction), new SqlParameter("@id", idAction));
            }
            else
                idAction = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
                {
                    ["IdDossier"] = dossier.Id, ["IdDepot"] = idDepot, ["IdInscriptionRegistre"] = idInscription, ["NumeroArrivee"] = numArrivee, ["DateArrivee"] = arrivee, ["CodeProcessus"] = demande.Code,
                    ["EtatAction"] = etatAction,
                }, ct);
            await InsererAsync(geste, "rcs.EvenementRegistre", "Id", new Dictionary<string, object?>
            {
                ["IdAction"] = idAction, ["Ordre"] = (short)1, ["TypeEvenement"] = code, ["DateEffet"] = effet, ["EstObjetDepot"] = objetDepot,
                // RAC n'a pas de texte (239 sur 239).
                ["Texte"] = code == "RAC" ? null : $"{developpe} du {effet:dd/MM/yyyy}",
            }, ct);
            var rang = Convert.ToInt32(await RelancesRsurv.Scalaire(geste, "SELECT ISNULL(MAX(Ordre), 0) FROM rcs.Mention WHERE IdDossier = @d", ct, new SqlParameter("@d", dossier.Id)), CultureInfo.InvariantCulture);
            await geste.InsererAsync("rcs.Mention", "Id", Present(await EditionsV2.ColonnesAsync(geste, "rcs.Mention", ct), new Dictionary<string, object?>
            {
                ["IdDossier"] = dossier.Id, ["IdAction"] = idAction, ["Texte"] = texte, ["EstDiffusable"] = true, ["EstDiffusableHistorique"] = true, ["Ordre"] = (short)(rang + 1), ["DateMention"] = jour,
                ["TypeMention"] = codeMention, ["NumeroMention"] = chrono, ["EstArticle60AEnvoyer"] = true,
            }), ct);

            var ferme = await FermerAsync(geste, dossier, code, idAction, devenir!, finSalaries, ct);
            await geste.EcrireAsync("""
                UPDATE rcs.Dossier SET EtatDossier = '5', DateRadiation = @j, ModifieLe = @j, DateMajInfogreffe = @j, DateMajIntergreffe = @j, DateCessation = COALESCE(@saisie, DateCessation, @effet) WHERE Id = @d
                """, ct, new SqlParameter("@j", jour), new SqlParameter("@saisie", (object?)cessation ?? DBNull.Value), new SqlParameter("@effet", (object?)cesse ?? DBNull.Value), new SqlParameter("@d", dossier.Id));

            var idAffaire = await AffaireAsync(geste, demande, ct);
            await geste.EcrireAsync($"""
                UPDATE rcs.Demande SET Etat = 'V', EstEnCours = 0, NumeroIndicatif = @gestion, ValideeLe = @maintenant WHERE Id = @id;{DemandesRcs.Lier("IdDossier", "@dossier", "@id")}{DemandesRcs.Lier("IdAction", "@action", "@id")}
                """, ct, new SqlParameter("@dossier", dossier.Id), new SqlParameter("@action", idAction), new SqlParameter("@gestion", dossier.Gestion),
                new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", demande.Id));
            await FormaliteOfficeV2.NumerosDeLaDemandeAsync(geste, demande.Id, chrono, ct, numDepot);
            await LigneRapportAsync(geste, demande.Id, "V", ct);
            if (enAttente is { } repondu) await ReclamationRefusV2.ReceptionAsync(geste, repondu, reception!.Value, survenus: true, ct);
            FacturationV2.Facturation? facture = null;
            int? idClientCree = null;
            if (facturation is not null)
            {
                (facture, idClientCree, var refusFacture) = await FacturationV2.EcrireAsync(geste, facturation, new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, idAffaire), ct);
                if (facture is null) return IssueGeste.Refuser(refusFacture!);
                if (reclamee) await FraisReclamationAsync(geste, enAttente!.Value, facture.Articles, ct);
            }
            var editions = new List<string>();
            foreach (var (modele, ordre, nombre, sceau, bac, sans, libelle) in new (string, short, short, string, string, string?, string)[]
                     {
                         ("EFORMA1_1_IMP", 1, 1, "signature", "NORMAL", SansLettre, "lettre d'envoi de la formalité"), ("FACT_3_IMP", 2, 1, "sceau-et-signature", "NORMAL", SansFacture, "facture"),
                         ("KBISXML_1_PDF", demande.Code == "RADAC" ? (short)4 : (short)3, demande.Code == "RADAC" ? (short)4 : physique ? (short)1 : (short)3, "sceau-et-signature", "SB", SansKbis, "extrait"),
                         ("CDAS_1_IMP", 6, 1, "sceau-et-signature", "SB", SansCertificat, "certificat de dépôt des actes"),
                         (EcrivainImmatriculation.EditionNotification, notifie ? (short)9 : (short)6, 1, "sceau-et-signature", "NORMAL", null, notifie ? "notification à l'autre greffe" : "notification au greffe du siège"),
                     })
                if ((sans is null ? EstSecondaire(demande.Code) || notifie : !Coche(S(EditionsRcsV2.Etape, sans))) && (sans != SansCertificat || depotActes) && (sans != SansFacture || facture is not null))
                {
                    var idLigne = await LignesEditionV2.AjouterAsync(geste, demande.Id, modele, ordre, null, sceau, ct, nombre, bac, rectoVerso: sans is not null, differe: sans is not null);
                    if (sans is null) await EcrivainImmatriculation.NotificationGreffeAsync(geste, idLigne, ct);
                    editions.Add(libelle);
                }
            int? idAnnonce = annonce is null ? null : await BodaccV2.EcrireRadiationAsync(geste, annonce, idAction, commercant, cesse ?? dejaCesse, ct);

            var message = $"Radiation enregistrée dans la base du greffe : dossier {gestion} de {dossier.Denomination} radié le {jour:dd/MM/yyyy} (motif {code}, effet au {effet:dd/MM/yyyy}), demande {demande.Numero} validée, " +
                          $"arrivée {numArrivee}, inscription {chrono}, {(numDepot is null ? "sans dépôt d'actes" : $"dépôt {numDepot} ({string.Join(", ", actes.Select(a => a.Piece))})")}" +
                          $"{(ferme == 0 ? "" : $", {ferme} établissement{(ferme > 1 ? "s" : "")} fermé{(ferme > 1 ? "s" : "")}")} ; {(facture is null ? $"sans facture : {(physique ? "la radiation d'un commerçant" : "une transmission universelle du patrimoine")} est gratuite" : facture.Message())} ; éditions mises dans la file : " +
                          $"{(editions.Count == 0 ? "aucune" : string.Join(", ", editions))} ; {(annonce is null ? "sans annonce BODACC" : BodaccV2.Message(annonce))}. La liasse XML du centre de formalités part le soir, si le greffe l'émet depuis la V3.";
            return IssueGeste.Ecrit(message, [demande.Id.ToString(CultureInfo.InvariantCulture)],
            [
                new TraceGeste("dossier", $"la radiation du dossier {gestion}", dossier.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Demande = demande.Numero, Motif = code, Arrivee = numArrivee, Chrono = chrono, Depot = numDepot, Effet = FormeLigne.Date(effet), Annonce = idAnnonce, Texte = texte }),
                .. facture?.Traces(idClientCree) ?? [],
            ]);
        }

        /// <summary>La réclamation, la mise en attente ou le refus d'une radiation sur notification (RY, écran « Radiation d'office ») : ceux d'une modification, sans facture.</summary>
        internal static async Task<IssueGeste> DeciderNotificationAsync(GesteEnCours geste, string numero, string gestion, CancellationToken ct)
        {
            var (demande, refus) = await DemandeAsync(geste, numero, ct, notification: true);
            if (demande is null) return IssueGeste.Refuser(IssueGeste.Champ(EcrivainFormaliteOffice.EtapeDossier, EcrivainFormaliteOffice.ChampNotification, refus!));
            var (dossier, refusDossier) = await DossierAsync(geste, demande, gestion, ct);
            return dossier is null ? IssueGeste.Refuser(IssueGeste.Champ(EtapeDossier, ChampGestion, refusDossier!)) : await DeciderAsync(geste, demande, dossier, ct);
        }

        /// <summary>La personne au commentaire de sa facture : le code de civilité, le nom d'usage, tous les prénoms, et le nom de naissance s'il diffère (« MME POIRIER Patricia Marie-Thérèse
        /// née ANTOINE »). fix-ok: cause mesurée le 24/12/2026 (lot 23 du plan-9ec7f16d) -- lue de la désignation courte des courriers (FormaliteOfficeV2.DossierAsync), que le lot 10 a passée à
        /// la civilité abrégée et au prénom d'usage : 8 radiations d'agents commerciaux sur 10 tirées au sort en différaient.</summary>
        internal static async Task<string?> NommeAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
        {
            await using var r = await geste.LireAsync("""
                SELECT TOP (1) RTRIM(Civilite) AS Civilite, RTRIM(Patronyme) AS Patronyme, RTRIM(NomUsage) AS NomUsage, RTRIM(Prenoms) AS Prenoms FROM rcs.InscritPhysique WHERE IdDossier = @d ORDER BY IdInscrit
                """, ct, new SqlParameter("@d", idDossier));
            if (!await r.ReadAsync(ct) || FormeLigne.Texte(r, "Patronyme") is not { Length: > 0 } patronyme) return null;
            var civilite = FormeLigne.Texte(r, "Civilite");
            // Une dame sans nom d'usage saisi se nomme par ses prénoms puis son nom de naissance (« MME Ana Maria née POPA » : 3 sur 3 dans RIG_DEV ; un nom d'usage égal reste en tête, 6 sur 6).
            var usage = FormeLigne.Texte(r, "NomUsage") is { Length: > 0 } u ? u : civilite == "MME" ? "" : patronyme;
            var naissance = string.Equals(usage, patronyme, StringComparison.OrdinalIgnoreCase) ? "" : $"{(civilite == "MR" ? "né" : "née")} {patronyme}";
            return string.Join(' ', new[] { civilite, usage, FormeLigne.Texte(r, "Prenoms"), naissance }.Where(x => x.Length > 0));
        }

        /// <summary>Les établissements encore ouverts que la radiation ferme (en tête, « L'ÉTABLISSEMENT ») ; ils gardent leur type et leur rang.</summary>
        private static async Task<int> FermerAsync(GesteEnCours geste, DossierModifie d, string code, int idAction, string devenir, DateTime? finSalaries, CancellationToken ct)
        {
            var types = d.TypeRcs switch { "B1" or "D1" or "C1" => code == "RAFU" ? "'EPM', 'EC', 'SPM'" : "'EPM', 'EC'", "AC" => "'APA'", "B2" or "D2" or "C2" => "'ESM', 'EC'", "A2" => "'EC'", _ => null };
            if (types is null) return 0;
            var ouverts = new List<(DestinataireDossierV2.Referent Ou, string Type)>();
            await using (var r = await geste.LireAsync($"SELECT Id, IdAdresse, TypeAdresse FROM rcs.Etablissement WHERE IdDossier = @d AND EstSupprime = 0 AND TypeAdresse IN ({types}) ORDER BY Ordre", ct,
                             new SqlParameter("@d", d.Id)))
                while (await r.ReadAsync(ct)) ouverts.Add((new DestinataireDossierV2.Referent(r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1)), r.GetString(2).Trim()));
            if (ouverts.Count == 0 || await FormaliteOfficeV2.DossierAsync(geste, d.Id, ct) is not { } fiche) return 0;
            // Le siège d'une société absorbée est supprimé (81 sur 110) ; le devenir que l'agent choisit est celui de ses établissements.
            foreach (var (ou, type) in ouverts) await EcrivainFormaliteOffice.FermerReferentAsync(geste, fiche, ou, idAction, finSalaries, ct, type == "SPM" ? "S" : devenir);
            return ouverts.Count;
        }

        internal static async Task<bool> AvecSirenAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
        {
            await using var r = await geste.LireAsync("SELECT Siren FROM rcs.Dossier WHERE Id = @d", ct, new SqlParameter("@d", idDossier));
            return await r.ReadAsync(ct) && FormeLigne.Texte(r, "Siren").Trim().Length > 0;
        }

        internal static async Task<BodaccV2.Commercant?> CommercantAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
        {
            var adresse = await DestinataireDossierV2.AdresseReferentAsync(geste, idDossier, ct) ?? 0;
            // Le nom commercial publié est celui de l'établissement (940 sur 940).
            var enseigne = await DemandeClotureeV2.ColonneAsync(geste, "rcs.Etablissement", "NomCommercial", ct) ? "NomCommercial" : "NULL";
            await using var r = await geste.LireAsync($"""
                SELECT TOP (1) Patronyme AS INSPP_PATRONYME, Prenoms AS INSPP_PRENOMS_ETAT_CIVIL, NomUsage AS INSPP_NOM_USAGE,
                       (SELECT TOP (1) {enseigne} FROM rcs.Etablissement WHERE IdDossier = @d AND TypeAdresse = 'EPP' AND EstSupprime = 0 ORDER BY Id) AS Enseigne
                FROM rcs.InscritPhysique WHERE IdDossier = @d ORDER BY IdInscrit
                """, ct, new SqlParameter("@d", idDossier));
            return await r.ReadAsync(ct) ? new BodaccV2.Commercant(FormeLigne.Texte(r, "INSPP_PATRONYME"), FormeLigne.Texte(r, "INSPP_PRENOMS_ETAT_CIVIL"), FormeLigne.Texte(r, "INSPP_NOM_USAGE"), FormeLigne.Texte(r, "Enseigne") is { Length: > 0 } nom ? nom : null, adresse) : null;
        }
    }
}
