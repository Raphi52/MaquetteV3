# Empeche le fichier de Docker (docker_data.vhdx) de grossir sans fin sur C:, sans arreter Docker ni supprimer une base.
#
#   python -I Outils/reserver-disque-docker.py              mesure : la place deja prise sur C:, et ce qui peut encore la faire grossir
#   python -I Outils/reserver-disque-docker.py --poser      pose la reserve, ou la complete
#   python -I Outils/reserver-disque-docker.py --retirer    l'enleve : Docker peut de nouveau grossir
#
# Pourquoi (02/01/2027, conv-3115) : C: s'est rempli trois fois en un jour, et la base commune est tombee a chaque fois. Le fichier pesait
# 258 Go pour 149 Go de contenu : 107 Go vides dedans, deja pris sur C:. Un bloc efface garde sa place dans le fichier, mais elle ne ressert
# que si Linux ecrit au MEME endroit du disque virtuel. Or ce disque fait 1 To, dont 757 Go jamais ecrits : Linux s'y etalait, et chaque jeu
# d'essai grossissait le fichier d'une dizaine de Go a cote des 107 Go vides.
# La reserve occupe ces endroits jamais ecrits avec des fichiers « fallocate » : rien n'est ecrit, rien n'est pris sur C:. Linux n'a plus
# que les endroits deja payes. Disque virtuel plein : les essais echouent, mais C:, Docker et Windows tiennent.
#
# Apres un compactage du fichier (Optimize-VHD), ou Docker reinstalle : relancer --poser quand Docker a repris la taille voulue.
import os, re, struct, subprocess, sys, uuid

FICHIER = os.path.join(os.environ['LOCALAPPDATA'], 'Docker', 'wsl', 'disk', 'docker_data.vhdx')
DISQUE = '/mnt/docker-desktop-disk'
RESERVE = DISQUE + '/lest-disque-c'
MARGE = 25          # Go laisses libres aux bases pendant la pose
BLOC = 4096         # un bloc ext4


def vm(script):
    p = subprocess.run(['wsl.exe', '-d', 'docker-desktop', '--', 'sh'], input=script.encode(), capture_output=True)
    if p.returncode:
        sys.exit('ECHEC, machine de Docker, code %d : %s' % (p.returncode, (p.stdout + p.stderr).decode('utf8', 'replace')[-800:]))
    return p.stdout.decode('utf8', 'replace')


def lire_places():
    """Les blocs du disque virtuel qui ont une place dans le fichier (pleins, ou effaces mais gardes), la taille d'un bloc, et combien n'en ont pas."""
    region = lambda g: uuid.UUID(g).bytes_le
    with open(FICHIER, 'rb') as f:
        def lire(ou, combien):
            f.seek(ou)
            return f.read(combien)
        tete = lire(0x30000, 65536)
        if tete[:4] != b'regi':
            sys.exit('ECHEC : %s n\'est pas un disque virtuel VHDX lisible.' % FICHIER)
        regions = {tete[16 + 32 * i:32 + 32 * i]: struct.unpack_from('<QI', tete, 32 + 32 * i) for i in range(struct.unpack_from('<I', tete, 8)[0])}
        table, longueur = regions[region('2dc27766-f623-4200-9d64-115e9bfd4a08')]
        infos = regions[region('8b7ca206-4790-4b9a-b8fe-575f050f886e')][0]
        entetes = lire(infos, 65536)
        champs = {entetes[32 + 32 * i:48 + 32 * i]: struct.unpack_from('<II', entetes, 48 + 32 * i) for i in range(struct.unpack_from('<H', entetes, 10)[0])}
        champ = lambda g, forme: struct.unpack(forme, lire(infos + champs[region(g)][0], struct.calcsize(forme)))[0]
        taille = champ('caa16737-fa36-4d43-b3b6-33f0aa44e76b', '<I')
        total = champ('2fa54224-cd1b-4876-b211-5dbed83bf4b8', '<Q') // taille
        secteur = champ('8141bf1d-a96f-4709-ba47-f233a8faab5f', '<I')
        # Une entree de suivi s'intercale tous les « rapport » blocs.
        rapport = (1 << 23) * secteur // taille
        entrees = struct.unpack('<%dQ' % (longueur // 8), lire(table, longueur))
    blocs = [entrees[n + n // rapport] for n in range(total)]
    # Etat 2 : mis a zero par Linux pour ses propres tables, sans place dans le fichier. Aucune base n'y ecrit.
    return {n for n, e in enumerate(blocs) if e >> 20}, taille, sum(1 for e in blocs if not e >> 20 and e & 7 != 2)


def libre():
    """Go que les bases peuvent encore ecrire."""
    return int(vm("df -Pk %s | tail -1 | awk '{print $4}'" % DISQUE)) / 1048576


def etendues(fichier):
    for ligne in vm('filefrag -b%d -e %s' % (BLOC, fichier)).splitlines():
        m = re.match(r'\s*\d+:\s*(\d+)\.\.\s*\d+:\s*(\d+)\.\.\s*(\d+):', ligne)
        if m:
            yield tuple(map(int, m.groups()))


def poser(places, taille):
    """Une tranche, aussi grande que la marge le permet ; les endroits deja payes sur C: sont rendus aussitot. Rend les Go gardes."""
    go = int(libre() - MARGE)
    if go < 1:
        return 0
    nom = '%s/%s' % (RESERVE, 'r' + uuid.uuid4().hex[:8])
    vm('mkdir -p %s && fallocate -l %dG %s' % (RESERVE, go, nom))
    par_bloc, trous, garde = taille // BLOC, [], 0
    for logique, debut, fin in etendues(nom):
        x = debut
        while x <= fin:
            bord = min(fin, x // par_bloc * par_bloc + par_bloc - 1)
            if x // par_bloc in places:
                ou, combien = logique + x - debut, bord - x + 1
                if trous and sum(trous[-1]) == ou:
                    trous[-1][1] += combien
                else:
                    trous.append([ou, combien])
            else:
                garde += bord - x + 1
            x = bord + 1
    if garde:
        vm('set -e\n' + ''.join('fallocate -p -o %d -l %d %s\n' % (ou * BLOC, combien * BLOC, nom) for ou, combien in trous))
    else:
        vm('rm ' + nom)
    return garde * BLOC / 2**30


def dire(taille, sans_place):
    utilise, reserve = (int(x) / 1048576 for x in vm(
        "df -Pk %s | tail -1 | awk '{print $3}'; du -sk %s 2>/dev/null | cut -f1 | grep . || echo 0" % (DISQUE, RESERVE)).split())
    print('Fichier de Docker : %.0f Go sur C:, pour %.0f Go de contenu.' % (os.path.getsize(FICHIER) / 2**30, utilise - reserve))
    print('Reserve posee : %.0f Go. Le fichier peut encore grossir de %.0f Go au plus.' % (reserve, max(0, sans_place * taille / 2**30 - reserve)))
    print('Les bases peuvent encore ecrire %.0f Go.' % libre())


def main():
    choix = sys.argv[1:]
    if choix not in ([], ['--poser'], ['--retirer']):
        sys.exit('Usage : reserver-disque-docker.py [--poser | --retirer]')
    if choix == ['--retirer']:
        vm('rm -rf ' + RESERVE)
    places, taille, sans_place = lire_places()
    if choix == ['--poser']:
        # Linux sert d'abord les plus grands vides : une tranche peut ne tomber que sur des endroits deja payes. Trois d'affilee : fini.
        vides = 0
        while vides < 3:
            garde = poser(places, taille)
            print('tranche : %.1f Go reserves' % garde, flush=True)
            vides = 0 if garde >= 1 else vides + 1
    dire(taille, sans_place)


main()
