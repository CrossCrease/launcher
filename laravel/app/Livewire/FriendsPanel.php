<?php

namespace App\Livewire;

use App\Support\CrossCreaseNet;
use App\Support\Launcher;
use Livewire\Component;

/**
 * Friends, read only: who is online, in which game and where, from this PC's CrossCrease ID.
 * Adding friends and answering requests stay in the desktop launcher and in every game's F3 panel.
 */
class FriendsPanel extends Component
{
    public function openLauncher(): void
    {
        $problem = Launcher::open();
        $this->dispatch('toast', kind: $problem ? 'error' : 'ok', text: $problem ?? 'CrossCrease is opening.');
    }

    public function render()
    {
        $me = CrossCreaseNet::id();
        $state = $me ? CrossCreaseNet::state() : null;
        $friends = $state['friends'] ?? [];
        return view('livewire.friends-panel', [
            'me' => $me,
            'state' => $state,
            'online' => array_values(array_filter($friends, fn ($f) => $f['online'])),
            'offline' => array_values(array_filter($friends, fn ($f) => ! $f['online'])),
        ]);
    }
}
