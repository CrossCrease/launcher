<div class="page-wrap settings">
    <header class="band"><div><h1>Settings</h1><p>CrossCrease app {{ \App\Support\Launcher::VERSION }}</p></div></header>

    <section class="panel">
        <h2>The CrossCrease launcher</h2>
        <p class="section-text">Play hands the game to the CrossCrease launcher (CrossCrease.exe), so every game starts exactly as it does there, with your settings, updates and online ID. Setting up a game, adding friends and joining CrossCreaseNet happen there too.</p>
        @if ($found['path'])
            <p class="found is-ok"><i></i>Using <code>{{ $found['path'] }}</code> <span class="muted">({{ $found['source'] }})</span></p>
        @else
            <p class="found is-bad"><i></i>CrossCrease.exe was not found in Documents\CrossCrease. Enter where it is below.</p>
        @endif
        <form wire:submit="save" class="path-form">
            <label for="launcher-path">CrossCrease.exe, or the folder it is in</label>
            <div class="path-row">
                <input id="launcher-path" type="text" wire:model="path" placeholder="C:\Users\you\Documents\CrossCrease\CrossCrease.exe" spellcheck="false">
                <button class="button is-primary" type="submit">Save</button>
                <button class="button" type="button" wire:click="open" @disabled(! $found['path'])>Open CrossCrease</button>
            </div>
            @error('path')<p class="field-error">{{ $message }}</p>@enderror
            <p class="muted">Leave it empty to let the app find it by itself. Tip: Shift + right-click CrossCrease.exe in Explorer and choose Copy as path.</p>
        </form>
    </section>

    <section class="panel">
        <h2>Where things are</h2>
        <dl class="where">
            @foreach ($rows as [$label, $value])
                <div><dt>{{ $label }}</dt><dd>{{ $value }}</dd></div>
            @endforeach
        </dl>
    </section>
</div>
