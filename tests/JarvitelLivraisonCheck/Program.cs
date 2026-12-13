using System.Runtime.InteropServices;
using System.Text.Json;
using RigV3.Verification;
using static RigV3.Verification.Preuve;

// La régression est fabriquée uniquement ici, sur la copie jetable. Le vérificateur
// ne sait ni provoquer ce défaut, ni produire un correctif.
var origine = File.ReadAllText(Composant);
var defaut = origine.Replace("""/[";\r\n]/""", """/[";\r]/""");
if (origine == defaut) throw new InvalidOperationException("La sonde ne correspond plus au composant.");
if (args is ["initialiser"])
{
    Console.WriteLine(Json(LivraisonLocale.Initialiser(defaut)));
    return 0;
}
if (args.Length != 0) return 2;

int controles = 0;
void Exiger(bool ok, string objet)
{
    if (!ok) throw new Exception("ECHEC " + objet);
    Console.WriteLine($"OK {++controles} - {objet}");
}

const string suivi = "7KQ2-M9XP";
var pilote = LivraisonLocale.Initialiser(defaut).Pilote;
var depassee = LivraisonLocale.Preparer(pilote, "0000-0001", 1);
File.WriteAllText(Path.Combine(depassee.Copie, Composant), origine);
var demande = LivraisonLocale.Preparer(pilote, suivi, 1);
string[] commande = ["livrer", pilote, suivi, "1", demande.Essai];
string fichier = Path.Combine(demande.Copie, Composant);
Exiger(File.ReadAllText(fichier) == defaut, "la copie seule perd la protection des sauts de ligne");
File.WriteAllText(fichier, origine);
var pret = await Commandes.Executer(["tester", .. commande.Skip(1)]);
Exiger(pret is { Code: 0, Sortie: Enveloppe { Resultat.Etat: "pret", Resultat.Servie: null } },
    "prêt ne signifie pas livré");
using (var instance = new LivraisonLocale(pilote))
    Exiger(instance.Courante().Source == defaut, "la vérification seule ne bascule rien");
var livre = await Commandes.Executer(commande);
Console.WriteLine(Json(livre.Sortie!));
Exiger(livre is { Code: 0, Sortie: Enveloppe { Resultat.Etat: "livre_verifie" } }, "livraison automatique");
var preuve = (Enveloppe)livre.Sortie;
Exiger(preuve.Resultat.Commandes.Where(c => c.Commande.StartsWith("node")).Select(c => c.Code)
    .SequenceEqual([10, 0, 0]), "même clic rouge, vert puis vert via HTTP");
var r = preuve.Resultat;
Exiger(r.Suivi == suivi && r.Revision == 1 && r.Source == Sha(defaut) && r.Proposition == Sha(origine)
    && r.Version == r.Servie && r.Version != r.Precedente && r.Commandes.Single(c => c.Code == 200) is {} get
    && get.Empreinte == r.Servie && Sha(Json(r)) == preuve.Preuve, "empreintes du suivi et des octets HTTP");
using (var instance = new LivraisonLocale(pilote))
{
    Exiger(Sha(await instance.OuvrirPage([])) == r.Version && instance.Relire(pilote).Source == defaut,
        "page servie après réouverture et version antérieure conservée");
}
string[] verifier = ["verifier", .. commande.Skip(1), preuve.Preuve];
var rejoue = await Commandes.Executer(verifier);
Exiger(rejoue.Code == 0 && Json(rejoue.Sortie!) == Json(preuve), "rejeu du reçu exact après livraison");

async Task Refuser(string objet, params string[] ligne)
{
    var refus = await Commandes.Executer(ligne);
    Exiger(refus.Code == 2 && Json(refus.Sortie!).Contains("\"etat\":\"refuse\""), objet);
}
await Refuser("une autre base devenue périmée ne peut pas écraser la livraison", "livrer", pilote,
    depassee.Base.Suivi, "1", depassee.Essai);
await Refuser("rejeu sous un autre suivi", "verifier", pilote, "0000-0002", "1", r.Essai, preuve.Preuve);
await Refuser("rejeu sous une autre révision", "verifier", pilote, suivi, "2", r.Essai, preuve.Preuve);
await Refuser("empreinte fournie inventée", "verifier", pilote, suivi, "1", r.Essai, Sha("inventé"));
await Refuser("double livraison de la même proposition", commande);
await Refuser("aucune option de destination", [.. commande, "--destination", "https://example.invalid/"]);
await Refuser("aucune traversée", "preparer", "../ailleurs", suivi, "1");
await Refuser("aucun partage réseau", "preparer", @"\\serveur\partage", suivi, "1");
await Refuser("aucun texte interprété comme commande", "preparer", pilote, suivi + " & echo", "1");
string dossier = Directory.GetParent(demande.Copie)!.FullName;
string recu = Path.Combine(dossier, "resultat.json");
var faux = Json(r with { Commandes = [new Mesure("auto-déclaré", 0, r.Version)] });
File.WriteAllText(recu, faux);
await Refuser("reçu falsifié", verifier);
await Refuser("même avec une empreinte recalculée par le modèle", [.. verifier.SkipLast(1), Sha(faux)]);
File.WriteAllText(recu, Json(r));
var etape = Path.Combine(dossier, "pret.json");
var originale = File.ReadAllText(etape);
File.WriteAllText(etape, "{}");
await Refuser("preuve intermédiaire falsifiée", verifier);
File.WriteAllText(etape, originale);

var essais = LivraisonLocale.Initialiser(defaut).Pilote;
Demande Proposer(int revision, string? texte = null)
{
    var d = LivraisonLocale.Preparer(essais, suivi, revision);
    File.WriteAllText(Path.Combine(d.Copie, Composant), texte ?? origine);
    return d;
}
string[] Ligne(Demande d) => ["livrer", essais, suivi, d.Base.Revision.ToString(), d.Essai];
var enCours = Proposer(1);
var autre = Proposer(2);
await Refuser("nouvelle révision déjà préparée", Ligne(enCours));
await Refuser("révision du suivi à rebours", "preparer", essais, suivi, "1");
File.WriteAllText(Path.Combine(autre.Copie, Test), "test réécrit");
await Refuser("ajout d'un contrôle dans la copie", Ligne(autre));
var plus = Proposer(3);
Directory.CreateDirectory(Path.Combine(plus.Copie, "Serveur", "Facturation"));
await Refuser("ajout hors liste même vide", Ligne(plus));
var sensible = Proposer(4, origine.Replace("telechargerTexte(", "detourner("));
await Refuser("fonction voisine dans le même fichier", Ligne(sensible));
var injection = Proposer(5, origine.Replace("l.map(cellule)", "fetch('https://example.invalid/')"));
await Refuser("code exécutable ou lien dans texteCsv", Ligne(injection));
var lie = Proposer(6);
string horsCopie = Path.Combine(LivraisonLocale.Racine, essais, "exterieur.tsx");
Exiger(CreerLien(horsCopie, Path.Combine(lie.Copie, Composant), 0), "témoin NTFS à deux noms");
await Refuser("lien physique vers l'extérieur", Ligne(lie));
var truque = Proposer(7);
var baseJson = Path.Combine(Directory.GetParent(truque.Copie)!.FullName, "base.json");
var initiale = File.ReadAllText(baseJson);
File.AppendAllText(baseJson, " ");
await Refuser("préparation réécrite", Ligne(truque));
await Refuser("nouvel essai interdit tant que la préparation est altérée", "preparer", essais, suivi, "8");
File.WriteAllText(baseJson, initiale);
var faussePreuve = Proposer(8);
File.WriteAllText(Path.Combine(Directory.GetParent(faussePreuve.Copie)!.FullName, "resultat.json"), Json(r));
await Refuser("résultat copié d'un autre essai avant exécution", Ligne(faussePreuve));

var sain = LivraisonLocale.Initialiser(origine).Pilote;
var intact = LivraisonLocale.Preparer(sain, suivi, 1);
File.WriteAllText(Path.Combine(intact.Copie, Composant), defaut);
await Refuser("défaut non reproduit sur une vraie base saine", "livrer", sain, suivi, "1", intact.Essai);
var incomplet = Proposer(9, origine.Replace("""/[";\r\n]/""", """/[";\n]/"""));
var regression = await Commandes.Executer(Ligne(incomplet));
Exiger(regression.Code == 2 && Json(regression.Sortie!).Contains("\"code\":11"),
    "le bouton passe mais le retour chariot seul régresse");

// Injecter une panne réelle après le changement de version, avant le GET final.
// Aucun commutateur de simulation n'est accessible à l'appelant en ligne de commande.
foreach (bool bloquer in new[] { false, true })
{
    var d = Proposer(bloquer ? 11 : 10);
    FileStream? occupe = null;
    try
    {
        var panne = await Commandes.Executer(Ligne(d), (local, id) =>
        {
            Exiger(local.EtatActuel().Version == id, "la version essayée est en place avant la panne");
            File.AppendAllText(local.Page(id), "corruption");
            if (bloquer) occupe = File.Open(local.Page(d.Base.IdPrecedente), FileMode.Open, FileAccess.Read, FileShare.None);
        });
        Console.WriteLine(Json(panne.Sortie!));
        using var document = JsonDocument.Parse(Json(panne.Sortie!));
        var bilan = document.RootElement.GetProperty("resultat").Deserialize<Resultat>(JsonSerializerOptions.Web)!;
        Exiger(bilan.Commandes.First(c => c.Commande.StartsWith("GET")).Code == 500,
            "le GET final détecte l'artefact corrompu");
        if (bloquer)
            Exiger(panne.Code == 4 && bilan.Etat == "echec_restauration" && bilan.Servie == null,
                "échec de restauration si l'ancienne version est inaccessible");
        else
        {
            using var instance = new LivraisonLocale(essais);
            Exiger(panne.Code == 3 && bilan.Etat == "restaure" && bilan.Servie == d.Base.Precedente
                && bilan.Commandes.Last().Code == 200 && Sha(await instance.OuvrirPage([])) == d.Base.Precedente,
                "restauration automatique, empreinte vérifiée par un second GET indépendant");
        }
    }
    finally { occupe?.Dispose(); }
}
using (var instance = new LivraisonLocale(essais))
{
    instance.Activer(new("inachevee", essais));
}
using (var reprise = new LivraisonLocale(essais))
    Exiger(reprise.Courante().Source == defaut && reprise.EtatActuel().Repli == null,
        "une interruption en pleine bascule reprend sur la version antérieure");
Exiger(File.ReadAllText(Composant) == origine, "vraie source inchangée");
Console.WriteLine($"JarvitelLivraisonCheck - {controles} contrôles");
return 0;

[DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode)]
static extern bool CreerLien(string nouveau, string existant, nint securite);
