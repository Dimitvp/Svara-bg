/** Every one-off sound the site can make. */
export type SoundCue =
  // Table
  | 'shuffle'         // the deck being riffled before a deal
  | 'deal'            // one card sliding to a seat
  | 'coin'            // стотинки landing in the pot or on the winner's stack
  | 'fold'            // cards tossed face-down
  | 'reveal'          // cards flipped face-up
  | 'svetlo'          // a player goes light (Светло)
  | 'turn'            // it's your move
  | 'tick'            // the last seconds of your move
  | 'win'             // you took the pot
  | 'svarka'          // a tie: fanfare
  | 'rocket'          // svarka fireworks
  | 'thunder'         // svarka lightning
  | 'seat'            // someone sat down
  | 'chat'            // a table chat message (also the "sound on" confirmation)
  // Квартал scenes
  | 'hop'             // Чечак landing a hop
  | 'land'            // Чечак stopping in a puff of dust
  | 'bike-bell'
  | 'meow'
  | 'lamp-buzz'       // a street lamp flickering
  | 'lamp-zap'        // the dying lamp
  | 'shooting-star'
  | 'gust'            // a gust of wind sweeping fallen leaves down the street
  | 'owl'             // a tawny owl somewhere in the квартал
  | 'cuckoo'
  | 'bag'             // a plastic bag tugged out of the bin by the wind
  | 'card-slap'       // a player at the bench slapping a card onto the newspaper
  | 'laugh';          // the bench players laughing
