$env:RIGV3_ETAT = "D:\SOurcees\Autowin-OS\.autowin-data\autowin-os\copies-de-taches\run-d80f14cc8481-1\.lot47\ui\accueil.json"
$env:RIGV3_SERVEUR = "http://127.0.0.1:5147"
$env:RIGV3_COMPTE = "ADMINISTRATEUR"
$env:RIGV3_GREFFES = "3801"
Remove-Item Env:RIGV3_VITE -ErrorAction SilentlyContinue
& powershell -NoProfile -File "D:\SOurcees\Autowin-OS\scripts\hdesk-lancer.ps1" -Id run-run-d80f14cc8481-1 -Executable "D:\SOurcees\Autowin-OS\.autowin-data\autowin-os\copies-de-taches\run-d80f14cc8481-1\bin\Debug\net10.0-windows\RigV3Desktop.exe" -Travail "lot 47 : captures DCA (facture, editions, par lot)"
