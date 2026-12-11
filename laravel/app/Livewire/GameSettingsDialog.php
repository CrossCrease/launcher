<?php

namespace App\Livewire;

use App\Support\GameSettings;
use App\Support\Launcher;
use App\Support\Library as Games;
use Livewire\Attributes\On;
use Livewire\Component;
use Throwable;

/**
 * A game's settings, as short pages with a menu (the desktop launcher's Game settings window): Play (choices and
 * toggles), Player (online ID, server), and Game files with the downloads. It opens on the page that needs attention.
 * Values are saved in the desktop launcher's own settings file, so Play in either launcher uses them.
 */
class GameSettingsDialog extends Component
{
    public string $game = '';

    public string $page = '';

    /** @var array<string, string> what is typed on the Player page */
    public array $typed = [];

    /** A setting change that asks first (NHL 17's online ID): [id, previous, value]. */
    public ?array $confirming = null;

    #[On('game-settings')]
    public function open(string $id, ?string $page = null): void
    {
        if (! GameSettings::for($id)) return;
        $this->game = $id;
        $this->confirming = null;
        $this->resetErrorBag();
        $this->loadTyped();
        $pages = $this->pages();
        $this->page = $page !== null && isset($pages[$page]) ? $page : $this->firstPage($pages);
    }

    public function close(): void
    {
        $this->game = '';
        $this->confirming = null;
    }

    public function show(string $page): void
    {
        if (isset($this->pages()[$page])) {
            $this->page = $page;
            $this->confirming = null;
            $this->resetErrorBag();
        }
    }

    public function toggle(string $id, bool $on): void
    {
        $settings = GameSettings::for($this->game);
        if (! $settings) return;
        try {
            if ($settings->setToggle($id, $on)) $this->dispatch('toast', kind: 'ok', text: 'Saved. The next Play uses it.');
        } catch (Throwable $e) {
            $this->dispatch('toast', kind: 'error', text: $e->getMessage());
        }
    }

    public function choose(string $id, string $value): void
    {
        $settings = GameSettings::for($this->game);
        if (! $settings) return;
        try {
            $problem = $settings->setChoice($id, $value);
            $this->dispatch('toast', kind: $problem ? 'error' : 'ok', text: $problem ?? 'Saved. The next Play uses it.');
        } catch (Throwable $e) {
            $this->dispatch('toast', kind: 'error', text: $e->getMessage());
        }
    }

    public function savePlayer(bool $confirmed = false): void
    {
        $settings = GameSettings::for($this->game);
        if (! $settings) return;
        $this->resetErrorBag();
        // A change the profile asks about first (renaming the online ID on the server runs in CrossCrease).
        if (! $confirmed) {
            foreach ($settings->playerSettings() as $s) {
                if (! $s['change'] || $s['secret']) continue;
                $previous = $s['saved'];
                $value = trim($this->typed[$s['id']] ?? '');
                if ($previous === null || ! GameSettings::valid($settings->setting($s['id']) ?? [], $previous)) continue;
                if ($value === '' || $value === $previous) continue;
                $this->confirming = [$s['id'], $previous, $value];
                return;
            }
        }
        $this->confirming = null;
        try {
            $problems = $settings->savePlayer($this->typed);
        } catch (Throwable $e) {
            $this->dispatch('toast', kind: 'error', text: $e->getMessage());
            return;
        }
        foreach ($problems as $id => $text) $this->addError('typed.'.$id, $text);
        if (! $problems) {
            $this->loadTyped();
            $this->dispatch('toast', kind: 'ok', text: 'Saved. The next Play uses it.');
        }
    }

    public function cancelChange(): void
    {
        $this->confirming = null;
    }

    /** Opens CrossCrease.exe itself, for what is done there (password, renaming, setting up, covers). */
    public function openLauncher(): void
    {
        $problem = Launcher::open();
        $this->dispatch('toast', kind: $problem ? 'error' : 'ok', text: $problem ?? 'CrossCrease is opening.');
    }

    /** Set up: hands the game to CrossCrease, which opens with it selected (or downloads what it needs). */
    public function setUp(): void
    {
        $game = Games::game($this->game);
        if (! $game || $game['state'] === Games::READY) return;
        $problem = Launcher::open($this->game);
        $this->dispatch('toast', kind: $problem ? 'error' : 'ok', text: $problem ?? 'CrossCrease opens with '.$game['name'].' selected.');
    }

    private function loadTyped(): void
    {
        $this->typed = [];
        $settings = GameSettings::for($this->game);
        if (! $settings) return;
        foreach ($settings->playerSettings() as $s) if (! $s['secret']) $this->typed[$s['id']] = $s['value'];
    }

    /** @return array<string, array{0: string, 1: string, 2: bool}> page => [title, where it stands, needs attention] */
    private function pages(): array
    {
        $settings = GameSettings::for($this->game);
        $game = Games::game($this->game);
        if (! $settings || ! $game) return [];
        $pages = [];
        $choices = $settings->choices();
        $toggles = $settings->toggles($game['location']);
        if ($choices || $toggles) {
            $parts = [];
            foreach ($choices as $c) {
                $label = collect($c['options'])->firstWhere('value', $c['value'])['label'] ?? $c['value'];
                $parts[] = preg_replace('/ \(.*$/', '', $label);
            }
            if (! $parts) foreach ($toggles as $t) if ($t['on']) $parts[] = $t['label'];
            $pages['play'] = ['Play', implode(' · ', $parts), false];
        }
        $player = $settings->playerSettings();
        if ($player) {
            $first = collect($player)->first(fn ($s) => ! $s['secret']);
            $pages['player'] = ['Player', $first ? ($first['saved'] ?: $first['label'].' not set') : '', $first && ! $first['saved']];
        }
        $title = $settings->profile['location_title'] ?? '';
        $pages['files'] = [$title !== '' ? $title : 'Game files', $game['location'] ? 'Found on this PC' : 'Not found yet', ! $game['location']];
        if ($settings->profile['packages'] ?? []) {
            $pages['downloads'] = ['Downloads', $game['missing'] ? 'Download needed' : 'Installed', (bool) $game['missing']];
        }
        return $pages;
    }

    private function firstPage(array $pages): string
    {
        foreach (['files', 'downloads', 'player'] as $key) if (($pages[$key][2] ?? false)) return $key;
        return (string) array_key_first($pages);
    }

    public function render()
    {
        $settings = $this->game !== '' ? GameSettings::for($this->game) : null;
        $game = $settings ? Games::game($this->game) : null;
        return view('livewire.game-settings-dialog', [
            'settings' => $settings,
            'g' => $game,
            'pages' => $game ? $this->pages() : [],
            'choices' => $settings && $this->page === 'play' ? $settings->choices() : [],
            'toggles' => $settings && $this->page === 'play' ? $settings->toggles($game['location']) : [],
            'player' => $settings && $this->page === 'player' ? $settings->playerSettings() : [],
            'installed' => $settings && $this->page === 'downloads' ? $settings->installed() : [],
            'launcherFound' => Launcher::find()['path'] !== null,
        ]);
    }
}
