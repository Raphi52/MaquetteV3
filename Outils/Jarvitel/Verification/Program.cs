// Depuis la racine du dépôt, après compiler.ps1 et la compilation de cet outil :
//   RigV3.Verification initialiser                         -> pilote (dev local uniquement)
//   RigV3.Verification preparer PILOTE SUIVI REVISION      -> essai et copie pour l'agent
//   RigV3.Verification tester   PILOTE SUIVI REVISION ESSAI  (facultatif, sans livraison)
//   RigV3.Verification livrer   PILOTE SUIVI REVISION ESSAI  -> {preuve,resultat}
//   RigV3.Verification verifier PILOTE SUIVI REVISION ESSAI PREUVE
//   RigV3.Verification ouvrir   PILOTE                    -> URL locale pendant deux minutes
// Conserver ESSAI et PREUVE depuis la sortie de ces processus de confiance, hors copie.
// Seuls code 0 et resultat.etat == "livre_verifie" après verifier permettent de conclure.
using System.Globalization;
using System.Text;
using RigV3.Verification;
using static RigV3.Verification.Preuve;
using static RigV3.Verification.LivraisonLocale;

Console.OutputEncoding = new UTF8Encoding(false);
var reponse = await Commandes.Executer(args);
if (reponse.Sortie != null) Console.WriteLine(Json(reponse.Sortie));
return reponse.Code;

namespace RigV3.Verification
{
    internal static class Commandes
    {
        internal static async Task<(int Code, object? Sortie)> Executer(string[] args,
            Action<LivraisonLocale, string>? apresBascule = null)
        {
            var journal = new List<Mesure>();
            try
            {
                if (args is ["initialiser"]) return (0, Initialiser(Reference));
                if (args is ["ouvrir", var id])
                {
                    await using var app = await Apercu(id);
                    Console.WriteLine(Json(new { url = app.Urls.Single() }));
                    await Task.Delay(TimeSpan.FromMinutes(2));
                    return (0, null);
                }
                if (args is not (["preparer", _, _, _] or ["livrer" or "tester", _, _, _, _]
                    or ["verifier", _, _, _, _, _]) ||
                    !int.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out int revision))
                    throw new Refus("Commande ou arguments non autorisés.");
                if (args[0] == "preparer") return (0, Preparer(args[1], args[2], revision));
                using var instance = new LivraisonLocale(args[1]);
                return await Eprouver(instance, args[2], revision, Identifiant(args[4]),
                    args[0] == "verifier" ? Identifiant(args[5]) : null, args[0] == "tester",
                    journal, apresBascule);
            }
            catch (Exception e)
            {
                return (2, new { etat = "refuse", raison = Motif(e), commandes = journal });
            }
        }

        // Pas de texte de l'agent, de chemin du poste ou de sortie libre d'un processus dans le retour.
        static string Motif(Exception e) => e is Refus ? e.Message : "Contrôle impossible : " + e.GetType().Name;

        static async Task<(int, object)> Eprouver(LivraisonLocale local, string suivi, int revision,
            string essai, string? preuve, bool tester, List<Mesure> journal, Action<LivraisonLocale, string>? apresBascule)
        {
            var b = local.VerifierBase(suivi, revision, essai, journal);
            var active = local.Courante();
            var precedente = local.Relire(b.IdPrecedente);
            Exiger(Sha(precedente.Source) == b.Source && Sha(precedente.Page) == b.Precedente,
                "Version de départ altérée.");
            var source = local.Proposition(essai);
            var page = Construire(source);
            var candidate = new VersionLocale(essai, source, page);
            var changement = Sha($"{Composant}\n{b.Source}\n{Sha(source)}");
            string recu = local.Fichier(essai, "resultat.json");
            string pret = local.Fichier(essai, "pret.json");
            bool relecture = preuve != null;
            Exiger(active == (relecture ? candidate : precedente), "Base périmée ou version remplacée.");
            Exiger(source != precedente.Source && page != precedente.Page, "Aucun changement effectif.");

            Resultat Bilan(string etat, string? servie) =>
                new(etat, b.Pilote, suivi, revision, essai, b.Commit, Controle, b.Source, changement,
                    Sha(source), Sha(page), b.Precedente, servie, b.CreeLe, [.. journal]);

            // Le reçu entier, date comprise, est recalculable depuis l'essai scellé.
            // Aucun champ du résultat à vérifier ne sert à le construire.
            string[] preuves = relecture ? ["pret.json", "resultat.json"] : [];
            local.VerifierDossier(essai, preuves);
            if (relecture)
                Exiger(Sha(Lire(recu)) == preuve, "Reçu modifié.");

            // Un crash ou une erreur de chargement (code 1) n'est jamais un défaut reproduit.
            Exiger(Jouer("base", precedente.Page, journal) == 10, "Défaut non reproduit sur la base.");
            Exiger(Jouer("proposition", page, journal) == 0, "Défaut persistant ou non-régression en échec.");
            var preparation = Bilan("pret", null);

            void VerifierEntrees()
            {
                local.VerifierDossier(essai, preuves);
                Exiger(local.VerifierBase(suivi, revision, essai) == b && local.Proposition(essai) == source &&
                    local.Relire(precedente.Id) == precedente, "Entrées modifiées en cours d'essai.");
            }

            if (!relecture)
            {
                VerifierEntrees();
                Exiger(local.Courante() == precedente, "Base périmée avant livraison.");
                if (tester) return (0, new Enveloppe(Sha(Json(preparation)), preparation));
                Creer(pret, Json(preparation));
                preuves = ["pret.json"];
                local.Poser(essai, source, page);
                VerifierEntrees();
                Exiger(local.Courante() == precedente, "Base périmée avant livraison.");
                local.Activer(new(essai, precedente.Id));
            }

            try
            {
                if (!relecture) apresBascule?.Invoke(local, essai);
                string servie = await local.OuvrirPage(journal);
                Exiger(servie == page && Jouer("instance", servie, journal) == 0,
                    "Le contrôle sur l'instance d'essai a échoué.");
                VerifierEntrees();
                Exiger(local.Relire(essai) == candidate && Lire(pret) == Json(preparation),
                    "Version essayée ou preuve intermédiaire modifiée.");
                Exiger(local.EtatActuel() == new Etat(essai, relecture ? null : precedente.Id),
                    "Instance remplacée pendant le contrôle.");
                var resultat = Bilan("livre_verifie", Sha(servie));
                string attendu = Json(resultat);
                if (!relecture) Creer(recu, attendu);
                local.VerifierDossier(essai, "pret.json", "resultat.json");
                Exiger(Lire(recu) == attendu && (!relecture || preuve == Sha(attendu)),
                    "Reçu incohérent avec le rejeu indépendant.");
                if (!relecture) local.Activer(new(essai));
                return (0, new Enveloppe(Sha(attendu), resultat));
            }
            catch (Exception panne) when (!relecture)
            {
                string? restauree = null;
                string motif = Motif(panne);
                try
                {
                    local.Activer(new(precedente.Id));
                    var retour = await local.OuvrirPage(journal);
                    Exiger(local.Courante() == precedente && Sha(retour) == b.Precedente,
                        "Empreinte de restauration incorrecte.");
                    restauree = Sha(retour);
                }
                catch (Exception e)
                {
                    motif += " / " + Motif(e);
                }
                var echec = Bilan(restauree != null ? "restaure" : "echec_restauration", restauree);
                var rapport = new { preuve = Sha(Json(echec)), resultat = echec, raison = motif };
                return (restauree != null ? 3 : 4, rapport);
            }
        }
    }
}
