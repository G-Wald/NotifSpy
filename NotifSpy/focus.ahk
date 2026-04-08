; NotifSpy - Focus Dofus Window
; Appelé par NotifSpy avec le nom du personnage en argument
; Compatible AutoHotkey v2

charName := A_Args.Length > 0 ? A_Args[1] : ""

if (charName != "") {
    ; Cherche une fenêtre Dofus contenant le nom du personnage
    if WinExist("ahk_exe Dofus.exe") {
        WinActivate("ahk_exe Dofus.exe")
    }
    ; Cherche aussi par titre de fenêtre contenant le nom
    if WinExist(charName) {
        WinActivate(charName)
    }
} else {
    ; Pas de nom : focus la première fenêtre Dofus trouvée
    if WinExist("ahk_exe Dofus.exe") {
        WinActivate("ahk_exe Dofus.exe")
    }
}

ExitApp()
