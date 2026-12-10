# Ręczny poziom: integracja serwera (bez XP)

## Co robi kod

- `.pov-level N` zapisuje poziom dla Steam ID gracza, potem ustawia jego `Equipment` i odczytuje `GetFullLevel()` jako potwierdzenie.
- `.pov-reset` wykonuje to samo dla zera. Obie komendy zachowują `adminOnly: false` do testów solo; nie są bezpiecznym ustawieniem dla publicznego serwera.
- Broń przenosi cały ręczny poziom w `Equipment.WeaponLevel._Value`; sumy `ArmorLevel` i `SpellLevel` wynoszą zero. Nie zmieniamy przedmiotów, slotów, mocy fizycznej/magicznej, durability ani odblokowań V Blood.
- Hooki po systemach poziomu broni/pancerza i `ModificationSystem` ponownie ustawiają te trzy sumy. Dodatkowy hook serwera sprawdza graczy co 500 ms, także po wejściu/odrodzeniu. Nie dodajemy XP ani własnej sieci; HUD nadal czyta replikowane `Equipment.GetFullLevel()`.
- Pierwsze wejście bez JSON oznacza poziom zero. JSON powstaje dopiero po komendzie. Aktualizacje wczytują stan z cache, nie zapisują plików w każdej klatce.
- Najpierw zapis na dysku, potem zmiana ECS. Uszkodzony JSON nie jest automatycznie nadpisywany; błędy są logowane, a odczyt ponawiany. Jeśli zapis się uda, ale ECS zawiedzie, następny przebieg ponowi zastosowanie.

## Oddzielne światy

Źródłem tożsamości jest `ServerRuntimeSettings.SaveDirectoryPath` z singletonu bieżącego świata **Server**. To pole sprawdzono w rzeczywistych interop DLL klienta i serwera. Nie używamy nazwy wyświetlanej serwera ani wspólnego katalogu konfiguracji jako tożsamości świata.

Pliki modu powstają wyłącznie tutaj:

```text
<BepInExRootPath>/PathOfVrising/progression/worlds/<SHA256 pełnej ścieżki świata>/<SteamID>.json
```

Ścieżka jest normalizowana (na Windows również wielkość liter). Pusta, względna lub będąca korzeniem dysku ścieżka jest odrzucana: brak awaryjnego wspólnego zapisu. Nie zapisujemy do katalogu save gry. Log `Manual progression world ready:` podaje katalog JSON. Cache jest czyszczony przy zmianie świata i zamknięciu serwera.

Ograniczenie tożsamości ścieżkowej: przeniesiony/kopiowany świat w innym katalogu ma osobny stan modu. Nowy świat utworzony dokładnie w starym katalogu dziedziczy jego stan modu. Dowiązania do tej samej lokalizacji nie są rozwiązywane. Równoczesne światy Server w jednym procesie są odrzucane.

## Sprawdzone poza grą

- Release `net6.0`: 0 ostrzeżeń, 0 błędów.
- Oddzielna kopia projektu skompilowana z interop `BepInEx_Server`: 0 ostrzeżeń, 0 błędów. Oryginalny projekt nadal używa swoich dotychczasowych ścieżek referencji.
- Izolowany test wykorzystuje prawdziwe źródła serwisu/storage/resolvera: 27 kontroli (reload, reset, izolacja światów, błędne ID, uszkodzony JSON, błąd zapisu, zachowanie cache, walidacja ścieżki). Katalog testowy w `~/.cache` jest usuwany automatycznie.
- Test **nie** uruchamia IL2CPP, Harmony, ECS ani replikacji. Kompilacja nie potwierdza kolejności systemów w żywej grze.

```sh
cd "/home/pawelstanior/projects/Path of Vrising/path_of_vrising"
env -i HOME="$HOME" PATH=/usr/bin:/bin DOTNET_CLI_TELEMETRY_OPTOUT=1 dotnet build -c Release --nologo
python3 tests/run-progression-smoke.py
git diff --check
```

Testowy C# ma rozszerzenie `.cs.txt`, aby nie trafił do DLL modu; runner kopiuje go do izolowanego projektu konsolowego .NET 8.

## Do sprawdzenia w grze po osobno autoryzowanym wdrożeniu

1. Wejdź do istniejącego świata. Sprawdź log inicjalizacji katalogu świata i brak błędów Harmony.
2. Wpisz `.pov-level 20`: komunikat potwierdzenia, HUD oraz poziom postaci powinny pokazywać 20.
3. Zdejmij/zmień broń, pancerz i biżuterię; sprawdź walkę bez broni, uszkodzony przedmiot oraz buffy zmieniające poziom (np. krew Brute). Poziom ma wracać do 20, statystyki samych przedmiotów mają działać. Zwróć uwagę także na krótkie skoki poziomu i wpływ na walkę.
4. Wyjdź i wejdź ponownie, następnie zrestartuj grę/serwer: nadal 20. Sprawdź także śmierć/odrodzenie i zmianę postaci.
5. `.pov-level -1` musi być odrzucone. `.pov-reset` daje zero, również po restarcie i ze sprzętem.
6. Jeżeli masz drugi świat, ustaw tam 7. Powrót do pierwszego nie może przenieść poziomu 7. Nie trzeba tworzyć nowego świata wyłącznie do pierwszego testu.
7. Klient bez świata Server nie może tworzyć serwerowych plików progresji. Sprawdź logi podczas wyjścia do menu.

Do czasu tych prób zachowanie w grze pozostaje **niezweryfikowane**. Hooki synchronizują zadania ECS i skanują graczy; rozwiązanie jest przeznaczone do obecnych testów solo, nie zostało profilowane dla dużego serwera. Nie gwarantujemy braku przejściowego poziomu pomiędzy systemami, szczególnie dla biżuterii/buffów: fallback działa co 500 ms. Inne mody zmieniające poziom mogą konkurować z tą integracją. Zakres komendy 0..16777216 wynika z dokładności całkowitych wartości `float`, a nie z potwierdzonego bezpiecznego balansu; do testów używaj zwykłych poziomów, np. 20.

## Pochodzenie wiedzy API

Metadata z zainstalowanych DLL (Mono.Cecil): `ProjectM.Shared` zawiera `Equipment`, `ServerRuntimeSettings`, `ModificationSystem`; `ProjectM.Gameplay.Systems` zawiera hooki poziomu broni/pancerza. Sprawdzono także `User.PlatformId`, `PlayerCharacter.UserEntity` i identyfikatory nadawcy VCF.

Porównanie z publicznym Bloodcraft, commit `7375f565adac4b5a0781b691a5ff1509ce480df8`: `Systems/Leveling/LevelingSystem.cs` oraz `Patches/GearLevelPatches.cs` potwierdzają wykorzystanie trzech sum Equipment i systemów gear-level. Kod tej integracji jest własny, bez kopiowania implementacji Bloodcraft; nie wymaga Bloodcraft.

```text
https://github.com/mfoltz/Bloodcraft/tree/7375f565adac4b5a0781b691a5ff1509ce480df8
```

DLL nie została wdrożona. Nie zmieniano zapisów ani konfiguracji gry; nie wykonano commit/push.

## Izolacja patchy przy starcie (10 grudnia 2026)

Wcześniej `Plugin.Load()` wywoływał assembly-wide `PatchAll`, więc klient instalował
również siedem serwerowych hooków progresji. Sprawdzenie `WorldType.Server` wewnątrz
`Tick` działa dopiero po zainstalowaniu i wywołaniu detouru: nie izoluje instalacji.
Teraz `Application.productName == "VRisingServer"` wybiera wyłącznie siedem hooków
serwera oraz komendy; klient dostaje wyłącznie dwa hooki HUD. Ten sam warunek
potwierdzono w IL zainstalowanego VCF (`VWorld.get_IsServer`).

Mono.Cecil na obu zestawach interop (`BepInEx` i `BepInEx_Server`) potwierdził,
że wszystkie używane `OnUpdate` oraz `ServerBootstrapSystem.OnDestroy` i
`UIDataSystem.OnDestroy` są zadeklarowane bezpośrednio w swoich klasach.
Hipoteza odziedziczonego `OnUpdate` NIE potwierdziła się. Nowy `PatchDeclared`
odrzuca brak własnej metody, żeby przyszła zmiana gry nie podpięła wspólnej bazy ECS.

Log klienta z 10 grudnia kończy się `Chainloader startup complete`, a `Player.log`
po inicjalizacji wejścia. Log serwera pochodzi z 9 grudnia. Nie ma stack trace,
który dowodziłby przyczyny zatrzymania. Poprawiono potwierdzony błąd izolacji patchy;
związek z zawieszeniem startu pozostaje hipotezą do weryfikacji po wdrożeniu.

```sh
python3 tests/check-patch-boundary.py
python3 tests/run-startup-smoke.py
```

Pierwszy test jest statyczny (przed poprawką FAIL na `PatchAll`). Drugi kompiluje
rzeczywisty `Plugin.cs` z kontrolowanymi atrapami API i wykonuje obie gałęzie `Load`,
sprawdza liczbę/stronę patchy, inicjalizację, komendy, unload i odrzucenie odziedziczonej
metody. Nie uruchamia prawdziwych detourów Harmony ani IL2CPP. Test persistence
nadal ma 27 kontroli. Testy nie zastępują próby startu gry i wejścia do świata.

Po osobno autoryzowanym wdrożeniu sprawdź nowy log klienta:
`Client HUD: 2 patches installed; server progression patches and commands skipped.`
oraz osobny log serwera: `Server progression: 7 patches installed; client HUD patches skipped.`
Następnie sprawdź HUD i komendy według checklisty powyżej. Bez tej próby nie uznajemy
problemu startu za potwierdzone rozwiązanie runtime.
