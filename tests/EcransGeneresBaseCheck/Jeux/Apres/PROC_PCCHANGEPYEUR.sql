-- « Affectation des écritures PC » (PROC_PCCHANGEPYEUR) : LE DROIT DE L'ECRAN (lot 20 du plan-78e3a1ea, 20/12/2026). La route des gestes exige
-- la fonction de l'ecran, PAYEURCHANGE (Serveur/Socle/EcransGeneres/DroitsDesGestes.cs ; VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:801).
-- Le bloc 4 de Jeux/Apres/PROC_PCCHANGEPYEUR.gestes joue « sans le droit EXPCOMPTA » au nom de banc.l4.sansdroit : comme dans RIG v2, cet
-- agent ouvre l'ecran par son menu d'Expresso (un droit direct de comptabilite, « menu PAYEURCHANGE », comme la reprise : RepriseDroits.cs)
-- sans avoir EXPCOMPTA. Pose JUSTE AVANT ces gestes (en-tete de Jeux/Apres dans Program.cs) : dans les jeux d'avant, banc.l4.sansdroit n'a
-- aucune fonction (les refus EDCHQEMIS, JCAISSE, GESTDATE), et l'ecran « Droits Expresso » (PROC_GESTDROITSEXP), deja joue, n'en voit rien.
INSERT INTO soc.CompteFonction (IdCompte, Fonction, Origine, Detail)
SELECT Id, 'PAYEURCHANGE', 'comptabilite', 'menu PAYEURCHANGE' FROM soc.Compte WHERE CompteWindows = 'banc.l4.sansdroit';
