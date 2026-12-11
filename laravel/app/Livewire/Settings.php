<?php

namespace App\Livewire;

use App\Support\CrossCreaseNet;
use App\Support\Launcher;
use Livewire\Attributes\Title;
use Livewire\Component;

#[Title('Settings')]
class Settings extends Component
{
    public string $path = '';

    public function mount(): void
    {
        $this->path = Launcher::settings()['launcher'] ?? '';
    }

    public function save(): void
    {
        $path = trim($this->path, " \t\"");
        if ($path === '') {
            Launcher::saveSetting('launcher', null);
            $this->dispatch('toast', kind: 'ok', text: 'CrossCrease.exe is found by itself again.');
            return;
        }
        if (is_dir($path)) $path = rtrim($path, '\\/').'\\CrossCrease.exe';
        $valid = Launcher::valid($path);
        if (! $valid) {
            $this->addError('path', 'No CrossCrease.exe there. Enter the file, or the folder it is in.');
            return;
        }
        Launcher::saveSetting('launcher', $valid);
        $this->path = $valid;
        $this->dispatch('toast', kind: 'ok', text: 'Saved. Play now goes through '.$valid.'.');
    }

    public function open(): void
    {
        $problem = Launcher::open();
        $this->dispatch('toast', kind: $problem ? 'error' : 'ok', text: $problem ?? 'CrossCrease is opening.');
    }

    public function render()
    {
        $id = CrossCreaseNet::id();
        return view('livewire.settings', [
            'found' => Launcher::find(),
            'rows' => [
                ['Your CrossCrease ID', $id ? $id['name'].' (from '.config('crosscrease.id_file').')' : 'None on this PC yet: join CrossCreaseNet in the CrossCrease launcher.'],
                ['Game profiles', config('crosscrease.profiles')],
                ['Launcher data', config('crosscrease.data_dir').' (game locations, covers, downloads; only game settings are changed here)'],
                ['This app\'s settings', Launcher::settingsFile()],
                ['Stats and online games', config('crosscrease.web_api')],
            ],
        ]);
    }
}
