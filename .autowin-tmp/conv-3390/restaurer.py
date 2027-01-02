# Remet des lignes à leur texte d'origine (1b9874b8b), d'après la correspondance ligne à ligne du diff.
import subprocess,re
S='Serveur/Socle/'
A={'AnalyseDepots/ReglesDca':[1374,1375],'Echanges/CasierDossierNumerique':[122],'Echanges/CorrectifsBanqueDeFrance':[78],
 'Echanges/CourrielsEchanges':[70,76,110],'Echanges/DivergencesBeneficiaires':[48],'Echanges/HypothequesMaritimes':[169,208,335],
 'Echanges/InfogreffeCommandes':[344,411],'Echanges/InfogreffeXsd':[166],'Echanges/NotificationsReponses':[73],'Echanges/RegistresEuropeens':[145,150],
 'Echanges/TransportFichiers':[188],'EcransGeneres/DepotsInstanceV2':[122],'EcransGeneres/EtapesInstanceV2':[410],'EcransGeneres/EcrivainSuiviIp':[1137],
 'EcransGeneres/EcrivainAvisPrealable':[43,227],'EcransGeneres/EcrivainImmatriculation.Fonds':[43,44,274],'EcransGeneres/EcrivainImmatriculation':[613,614,616],
 'EcransGeneres/EcrivainModificationRcs.Fonds':[423,426],'EcransGeneres/EcrivainModificationRcs':[1332,1333],'EcransGeneres/EcrivainEncaissementsExpresso':[495],
 'EcransGeneres/EcrivainGestionComptesPc':[454,457],'EcransGeneres/EcrivainTauxTva':[208],'EcransGeneres/EcrivainComptabiliteGenerale':[1655,2204],
 'EcransGeneres/EcrivainInscriptionsMasse.Lot':[232,336],'EcransGeneres/EcrivainRegistreDesPc':[78],'EcransGeneres/EtatsEndettementLiberes':[97],
 'EcransGeneres/EcrivainComptesPc':[919],'EcransGeneres/EcrivainExpertises':[762,803],'EcransGeneres/EcrivainRelancesFactures':[692,693],
 'EcransGeneres/EcrivainTvaExpresso':[835,1115],'EcransGeneres/EcrivainEditionTarifs':[86],'EcransGeneres/EcrivainClientsExpresso':[353],
 'EcransGeneres/LecteurEtatAffaire':[70],'EcransGeneres/LecteurStatistiquesExpresso':[169],'EcransGeneres/LecteurClientsExpresso':[516,517,518],
 'Recommandes/LettresRecommandees':[193],'EcransMain/EcritureCommandesWeb':[372],'EcransMain/EcritureDocumentsRequi':[349],
 'EcransMain/PiecesCommandesWeb':[184],'EcransMain/RejetCommandesWeb':[415,441,449],'EcransMain/AnomaliesEnrolement':[322,384,393],
 'Courriers/ModuleCourriers':[105,112]}
spec={S+k+'.cs':v for k,v in A.items()}
spec.update({'Pont/EcranCommandesWeb.cs':[852,853],'Pont/EcranCommandesWebSaisie.cs':[127],'Pont/ClientsEnvoi.cs':[129],'Pont/EcranClientsBase.cs':[38],
 'Pont/EcransGeneres/InscriptionsMasse.cs':[11],'Pont/EcransGeneres/SurveillancesRecues.cs':[8],
 'Pont/PlanTravail.cs':[458,691,719,1064,1065,1066,2653,2660],'Pont/PlanTravailPalette.cs':[469],'Pont/EcranTachesLot.cs':[329,347]})
def lire(p):
    b=open(p,'rb').read(); return b.decode('utf-8').split('\n')
def ecrire(p,L): open(p,'wb').write('\n'.join(L).encode('utf-8'))
n=0
for p,nums in spec.items():
    d=subprocess.run(['git','diff','-U0','1b9874b8b','HEAD','--',p],capture_output=True,text=True,encoding='utf-8').stdout
    carte={}
    for m in re.finditer(r'^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@',d,re.M):
        a,na,b,nb=int(m[1]),int(m[2] or 1),int(m[3]),int(m[4] or 1)
        if na==nb:
            for k in range(na): carte[b+k]=a+k
    orig=subprocess.run(['git','show','1b9874b8b:'+p],capture_output=True).stdout.decode('utf-8').split('\n')
    L=lire(p)
    for x in nums:
        if x not in carte: print('non change',p,x); continue
        L[x-1]=orig[carte[x]-1]; n+=1
    ecrire(p,L)
for p in ['Metier/CourriersDivers.cs','Metier/SimulationEdi.cs','Pont/ApercuKbis.cs']:
    subprocess.run(['git','checkout','1b9874b8b','--',p],check=True); n+=1
def rep(p,a,b,c=1):
    global n
    s=open(p,'rb').read().decode('utf-8')
    assert s.count(a)>=1,(p,a); s=s.replace(a,b,c); open(p,'wb').write(s.encode('utf-8')); n+=1
rep('Pont/EcranCommandesWeb.cs','new("Complément", "Complément (service, contact)"','new("Complement", "Complément (service, contact)"')
# Les accents faux posés par la conversion.
rep(S+'AnalyseDepots/ReglesDca.cs','la société à pris fin','la société a pris fin')
rep(S+'EcransGeneres/EcrivainModificationRcs.Secondaire.cs','la société à déjà','la société a déjà')
rep(S+'EcransGeneres/EcrivainModificationRcs.cs','de la société à déjà cessé','de la société a déjà cessé')
rep('Metier/VraisemblanceDossier.cs','la société à pu changer','la société a pu changer')
rep(S+'Chaines/ServiceChaines.cs','FACTURÉ ou AVOIR','FACTURE ou AVOIR')
rep('Metier/RecherchePalette.cs','· dépose le {','· déposé le {')
rep(S+'Echanges/EnvoiAvisRcsBanqueDeFrance.cs','avis), dépose dans','avis), déposé dans')
for a,b in [("aujourd hui","aujourd\\'hui"),]: pass
print('remis',n)
