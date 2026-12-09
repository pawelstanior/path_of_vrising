# Pierwszy HUD klienta — integracja i testy

## Zakres
- `UI/ExperienceHud.cs`: niezależny od komend HUD w lewym dolnym rogu `UICanvasBase.HUDParent`.
- Środek pokazuje `Equipment.GetFullLevel()` lokalnej postaci (liczba całkowita zaokrąglona w dół), odświeżanie co 0,1 s. To poziom ekwipunku, nie poziom XP.
- Cztery własne warstwy PNG 960x960 RGBA osadzone w DLL. Nie kopiować `preview-only.png`.
- XP ma `Image.FillMethod.Radial360`, od góry zgodnie z ruchem wskazówek zegara, ale `fillAmount = 0`. Brak backendu XP, zapisu progresji i synchronizacji sieciowej.
- Nowy tekst TMP pożycza font/materiał z rzeczywistego HUD-u gry; nie klonuje skryptów gry.
- Wyłącznie `WorldType.Client`; brak zapisu komponentów ECS i brak obiektów HUD na świecie serwera.
- Prefiks `UIDataSystem.OnDestroy`, brak lokalnej postaci i `Plugin.Unload` sprzątają obiekty/tekstury/sprite. Unikalna nazwa i właściciel zapobiegają duplikatom. Raycast wyłączony na wszystkich grafikach/tekście i CanvasGroup.
- Błędy HUD-u nie powinny przerywać aktualizacji gry: pierwszy wyjątek jest logowany, kolejne próby co 5 s.

## Konfiguracja
Po pierwszym uruchomieniu klienta: `BepInEx/config/PathOfVrising.cfg`, sekcja `[ExperienceHud]`:

```ini
Enabled = true
Size = 180
OffsetX = 24
OffsetY = 24
```

Wartości w jednostkach istniejącego canvasu gry, nie gwarantowanych pikselach fizycznych. Rozmiar 80–480. Offset odnosi się do dolnego/lewego brzegu kwadratu. Pozycja ograniczana do rozmiaru rodzica. Edytować przy wyłączonej grze i uruchomić ponownie; ta wersja nie dodaje panelu ustawień ani obserwatora pliku konfiguracji.

## Build na PC, poza zadaniem C# Dev Kit
```bash
cd "/home/pawelstanior/projects/Path of Vrising/path_of_vrising"
env -i HOME="$HOME" PATH=/usr/bin:/bin DOTNET_CLI_TELEMETRY_OPTOUT=1 dotnet build -c Release --nologo
```

Artefakt: `bin/Release/net6.0/PathOfVrising.dll`. Referencje gry/BepInEx mają `Private=false`. Nie dystrybuować bibliotek gry ani inspektora metadanych. Istniejąca zależność VampireCommandFramework pozostaje wymagana.

## Wdrożenie — jeszcze NIE wykonane
1. Zamknąć grę. Znaleźć i zachować kopię dotychczasowego `PathOfVrising.dll` z katalogu pluginów klienta.
2. Zastąpić TYLKO tę DLL wersją `bin/Release/net6.0/PathOfVrising.dll` w `.../VRising/BepInEx/plugins/` (ewentualnie w jej istniejącym podkatalogu). Utrzymywać jedną kopię pluginu, nie dokładać drugiej w innym podkatalogu.
3. Nie kopiować do `BepInEx_Server`; HUD nie wymaga wdrożenia na serwer. Nie potrzeba zewnętrznego katalogu Assets.
4. Uruchomić klienta i sprawdzić `BepInEx/LogOutput.log`, szczególnie błędy Harmony/Experience HUD.

Pełny katalog gry: `/home/pawelstanior/.steam/debian-installation/steamapps/common/VRising`.

## Obowiązkowy test ręczny (jeszcze NIE wykonany)
- Menu główne: brak HUD-u. Wejście do świata: dokładnie jeden HUD, brak utrudnień klikania pod nim.
- Porównać liczbę z poziomem ekwipunku w grze, zakładać/zdejmować broń i pancerz, zmieniać przedmioty; obserwować również ułamkowe modyfikatory poziomu.
- Pierścień pozostaje pusty (widoczny track), żadnych fikcyjnych procentów XP.
- Rozłączyć się/wyjść do menu: HUD znika. Połączyć się ponownie kilka razy: jeden HUD, aktualny poziom, brak narastających błędów.
- Śmierć/odrodzenie, teleport i ekran ładowania: brak starej liczby/duplikatów po powrocie.
- Zmienić rozdzielczość, proporcje ekranu, skalę interfejsu oraz sterowanie klawiatura/gamepad. Ocenić czy `HUDParent` zapewnia prawidłowe skalowanie/widoczność i czy HUD nie zasłania czatu.
- Sprawdzić `Enabled=false`, zmieniony rozmiar i offset po ponownym uruchomieniu.
- Singleplayer: klient ma HUD, lokalny świat serwera go nie tworzy; sprawdzić log serwera. Opcjonalny kontrolowany test dedykowanego serwera powinien potwierdzić brak błędów ładowania/patchowania, ale nie jest potrzebny do wdrożenia klienta.

## Zweryfikowane bez uruchamiania gry
Build Release zakończył się bez ostrzeżeń i błędów. Inspekcja Mono.Cecil wykazała cztery zasoby o poprawnych nazwach, identyczne bajtowo z PNG w Assets/Hud. Obrazy źródłowe istnieją, wszystkie 960x960 RGBA z przezroczystością. `Commands.cs` pozostawiono bez zmian względem stanu przed pracą.
API odczytano z lokalnych DLL gry (m.in. ProjectM.HUD, ProjectM.Shared, Unity.Entities). Upstream Eclipse wykorzystano jedynie do sprawdzenia nazw/interakcji API; implementacja własna, bez kopiowania kodu.

Nie zweryfikowano działania patchy IL2CPP, wyglądu, miejsca HUD-u, aktualizacji poziomu ani cyklu życia w działającej grze. Kompilacja nie jest testem runtime. Pierwsze uruchomienie może wymagać dopasowania rodzica canvasu/warstwy, fontu lub hooka do tej wersji gry.
