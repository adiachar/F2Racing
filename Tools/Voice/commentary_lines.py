# commentary_lines.py — the race commentary's lines (Commentary.cs plays them; make_commentary.py voices them).
# Two commentators (Adi, Dec 6: two men): L = the lead (play-by-play), X = the expert (colour).
# Each line: (clip name, speaker, text, speed, energy 0..1, rise at the end 0..0.3).
# Names are spelled the way the TTS should say them (Kokoro / espeak): "Rasska" for Raske, "Eesay Bay" for Ise Bay.
# The player is "our driver" (a typed name can't be voiced; no pronouns, so it fits anyone).
# Clip names are looked up by Commentary.cs: keep them in step.

CIRCUITS = {  # circuit id (Circuits.All) -> (spoken name with "the", short spoken name)
    "monaco": ("the Porto Rayahlay Street Circuit", "Porto Rayahlay"),
    "spa": ("the Ardennes Forest Circuit", "the Ardennes Forest"),
    "monza": ("the Autodromo del Parco", "Parco"),
    "silverstone": ("the Old Airfield Circuit", "the Old Airfield"),
    "suzuka": ("the Eesay Bay Circuit", "Eesay Bay"),
    "austin": ("the Texas Hill Country Circuit", "Texas Hill Country"),
    "budapest": ("the Danube Valley Ring", "the Danube Valley Ring"),
    "catalunya": ("the Circuit del Vayyess", "the Vayyess"),
    "spielberg": ("the Styrian Alpine Ring", "the Styrian Alpine Ring"),
    "zandvoort": ("the North Sea Dunes Circuit", "the North Sea Dunes"),
}

CIRCUIT_FLAVOUR = {
    "monaco": "Porto Rayahlay. Tight streets, barriers everywhere, and almost nowhere to pass. Grid position is everything here.",
    "spa": "The Ardennes Forest. Long, fast and flowing, and the weather here can change in a heartbeat.",
    "monza": "Parco is the temple of speed. Low wings, long straights, and huge braking into the chicanes.",
    "silverstone": "The Old Airfield. Fast, sweeping corners. This is where a great car really shines.",
    "suzuka": "Eesay Bay. That figure of eight, the snaking esses. A proper driver's circuit.",
    "austin": "Texas Hill Country. That steep climb up to turn one always makes for a wild start.",
    "budapest": "The Danube Valley Ring. Twisty, dusty, and so hard to overtake.",
    "catalunya": "Every team knows the Vayyess inside out, so the margins today will be tiny.",
    "spielberg": "The Styrian Alpine Ring. A short lap, big climbs, and heavy braking zones made for overtaking.",
    "zandvoort": "The North Sea Dunes. Banked corners, dunes all around, and a packed crowd.",
}

# the career calendar (Season.CalendarIds), round by round
ROUNDS = [
    "Welcome to the opening round of the season, the Japanese Grand Prix, here at Eesay Bay!",
    "Welcome to round two, the Monaco Grand Prix, on the streets of Porto Rayahlay!",
    "Welcome to round three, the Spanish Grand Prix, at the Circuit del Vayyess!",
    "Welcome to round four, the Austrian Grand Prix, at the Styrian Alpine Ring!",
    "Welcome to round five, the British Grand Prix, at the Old Airfield Circuit!",
    "Welcome to round six, the Belgian Grand Prix, at the Ardennes Forest Circuit!",
    "Welcome to round seven, the Hungarian Grand Prix, at the Danube Valley Ring!",
    "Welcome to round eight, the Dutch Grand Prix, at the North Sea Dunes Circuit!",
    "Welcome to round nine, the Italian Grand Prix, at the Autodromo del Parco!",
    "Welcome to the season finale, the United States Grand Prix, in Texas Hill Country!",
]

# the grid's surnames (AiDriver.DriverProfile.Grid, Season: Raske) -> spoken
DRIVERS = {
    "arden": "Arden", "voss": "Voss", "hartwell": "Hartwell", "lindqvist": "Lindqvist", "rowe": "Rowe",
    "pascoe": "Pascoe", "haddad": "Haddad", "salazarrey": "Salazar Rey", "albrecht": "Albrekt", "alvaro": "Alvahro",
    "garnier": "Garnyay", "holz": "Holts", "okafor": "Oh-kah-for", "tanaka": "Tanaka", "bergman": "Bergman",
    "bastos": "Bastohss", "colombo": "Colombo", "lindahl": "Lindahl", "paredes": "Pah-ray-dess",
    "bergstrom": "Bergstrom", "strand": "Strand", "raske": "Rasska",
}

# race lengths the game can give (PhysicsCheck "lengths": every circuit x race distance, and the menu's laps)
LAPS = [1, 3, 5, 6, 7, 8, 10, 11, 13, 14, 17, 18, 22, 23, 26, 27, 28, 33, 35, 36, 44, 46, 52, 53, 56, 66, 70, 71, 72, 92]

ONES = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve",
        "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"]
TENS = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"]
ORD = {1: "first", 2: "second", 3: "third", 4: "fourth", 5: "fifth", 6: "sixth", 7: "seventh", 8: "eighth", 9: "ninth",
       10: "tenth", 11: "eleventh", 12: "twelfth", 13: "thirteenth", 14: "fourteenth", 15: "fifteenth",
       16: "sixteenth", 17: "seventeenth", 18: "eighteenth", 19: "nineteenth", 20: "twentieth"}


def words(n):
    if n < 20: return ONES[n]
    t, o = divmod(n, 10)
    return TENS[t] + ("" if o == 0 else " " + ONES[o])


def ordinal(n):
    if n in ORD: return ORD[n]
    t, o = divmod(n, 10)
    return TENS[t] + " " + ORD[o] if o else TENS[t][:-1] + "ieth"


def lines():
    L = []
    def add(name, spk, text, speed, e, rise=0.0): L.append((name, spk, text, speed, e, rise))

    # ---- the opening: quick race (two per circuit), career (one per round), anywhere else
    for cid, (full, _) in CIRCUITS.items():
        add(f"open_q_{cid}_a", "L", f"Welcome to {full}! It's race day, and the grid is ready to go!", 1.17, 0.7)
        add(f"open_q_{cid}_b", "L", f"Hello, and welcome to {full}! What a day for a motor race!", 1.17, 0.7)
    add("open_any_a", "L", "Welcome, everyone! It's race day, and the grid is ready to go!", 1.17, 0.7)
    add("open_any_b", "L", "Hello, and welcome! What a day for a motor race!", 1.17, 0.7)
    for r, t in enumerate(ROUNDS): add(f"open_r{r}", "L", t, 1.17, 0.7)

    # ---- the expert on the circuit and the weather
    for cid, t in CIRCUIT_FLAVOUR.items(): add(f"circ_{cid}", "X", t, 1.13, 0.4)
    add("wx_dry", "X", "Dry and warm conditions today, so the grip should be good right from the start.", 1.13, 0.4)
    add("wx_damp", "X", "The track is still damp in places, so the opening laps could be very tricky.", 1.13, 0.45)
    add("wx_wet", "X", "And it's properly wet out there. One mistake in this spray could end the race.", 1.13, 0.5)

    # ---- the grid: pole, the player's slot, what to expect
    for key, nm in DRIVERS.items(): add(f"pole_{key}", "L", f"{nm} starts from pole position today.", 1.17, 0.55)
    add("pole_you", "L", "And it's our driver on pole position!", 1.17, 0.8)
    add("grid_p2", "L", "And our driver starts second, right there on the front row!", 1.17, 0.65)
    for p in range(3, 23): add(f"grid_p{p}", "L", f"And our driver lines up {ordinal(p)} on the grid.", 1.17, 0.5)
    add("exp_front", "X", "From up there, it's all about a clean getaway, and leading into turn one.", 1.13, 0.45)
    add("exp_mid", "X", "From the midfield, a strong launch could be worth a handful of places.", 1.13, 0.45)
    add("exp_back_long", "X", "Starting further back, patience is the key. It's a long race, and the chances will come.", 1.13, 0.4)
    add("exp_back_short", "X", "Starting further back, in a race this short, it has to be all out attack from the very first corner.", 1.15, 0.55)
    add("nem_v", "L", "And all eyes on Viktor Rasska, the seven times champion, hunting for an eighth title.", 1.17, 0.55)
    add("nem_n", "L", "And keep an eye on Nico Rasska. That rivalry is far from over.", 1.17, 0.55)
    for n in LAPS:
        if n == 1: add("laps_1", "L", "Just one lap today. A flat out sprint to the flag!", 1.17, 0.75)
        else: add(f"laps_{n}", "L", f"{words(n).capitalize()} laps of racing lie ahead.", 1.17, 0.55)

    # ---- the pit exit (Full start with a pit lane), the tyre card, the formation lap
    add("pit_open", "L", "The pit exit is open, and the cars are heading out to the grid!", 1.17, 0.6)
    add("tyres_dry", "X", "Now, the big decision. Which tyres to start the race on?", 1.13, 0.45)
    add("tyres_wet", "X", "Now, the big call on tyres. Slicks, intermediates, or full wets?", 1.13, 0.5)
    add("form_go", "L", "And they're away on the formation lap!", 1.17, 0.7)
    add("form_x_a", "X", "Lots of weaving now, to get some heat into the tyres and the brakes.", 1.13, 0.4)
    add("form_x_b", "X", "Brake checks, a bit of weaving... the nerves are really building now.", 1.13, 0.45)
    add("form_x_wet", "X", "Spray everywhere already, and this is only the formation lap!", 1.13, 0.5)

    # ---- the lights and the start
    add("lights_a", "L", "The grid is set... here come the lights!", 1.15, 0.8, 0.12)
    add("lights_b", "L", "Everyone's in position... and here come the lights!", 1.15, 0.8, 0.12)
    add("go_a", "L", "Lights out, and away we go!", 1.2, 1.0, 0.18)
    add("go_b", "L", "It's lights out, and here we go!", 1.2, 1.0, 0.18)
    add("go_c", "L", "And they're off! Lights out, and away they go!", 1.22, 1.0, 0.18)
    add("st_up2", "L", "What a start from our driver! Places gained already!", 1.2, 0.95)
    add("st_up1", "L", "A good getaway from our driver, up one place!", 1.18, 0.7)
    add("st_same", "X", "A clean start from our driver, holding position.", 1.13, 0.45)
    add("st_down", "L", "Oh, a slow getaway from our driver! Places lost there.", 1.18, 0.75)
    add("st_lead", "L", "And our driver holds onto the lead!", 1.2, 0.9)
    add("st_jump", "X", "Hold on, did our driver move before the lights? That looks like a jump start!", 1.15, 0.7)
    return L


# ------------------------------------------------------------------ in-race (Settings "Full race"; its own pack, race.bytes)
def race_lines():
    L = []
    def add(name, spk, text, speed, e, rise=0.0): L.append((name, spk, text, speed, e, rise))

    # names: the leader, the winner, a pass on / by the player
    for key, nm in DRIVERS.items():
        add(f"lead_{key}", "L", f"{nm} takes the lead!", 1.2, 0.85)
        add(f"win_{key}", "L", f"{nm} wins the race!", 1.2, 1.0)
        add(f"by_{key}", "L", f"{nm} is through on our driver!", 1.2, 0.8)
        add(f"on_{key}", "L", f"Our driver is past {nm}!", 1.2, 0.85)
    # the player's passes
    add("ov_a", "L", "Up the inside... and through! What a move from our driver!", 1.2, 0.95)
    add("ov_b", "L", "And that's a place gained for our driver!", 1.2, 0.8)
    add("ov_c", "L", "Our driver makes it stick! Brilliant!", 1.2, 0.9)
    add("ovx_a", "X", "Lovely. Late on the brakes, and no way back for the other car.", 1.14, 0.55)
    add("ovx_b", "X", "That's how you do it. Patient, then decisive.", 1.14, 0.5)
    add("ovx_c", "X", "A great exit from the corner set that one up perfectly.", 1.14, 0.5)
    add("lost_a", "L", "Oh, our driver loses a place there!", 1.2, 0.75)
    add("lost_b", "L", "And our driver has been passed! That's a place gone.", 1.2, 0.7)
    add("lostx_a", "X", "Not much our driver could do. The other car just had more speed there.", 1.14, 0.45)
    add("lostx_b", "X", "A bit too defensive, and it cost a place.", 1.14, 0.45)
    # the lead
    add("lead_you_a", "L", "Our driver takes the lead! What a moment!", 1.2, 1.0)
    add("lead_you_b", "L", "Into the lead goes our driver! Fantastic!", 1.2, 1.0)
    add("leadx", "X", "Now the hard part. Leading from the front, with everyone chasing.", 1.14, 0.5)
    add("lead_lost", "L", "And our driver has lost the lead!", 1.2, 0.8)
    # contact, off the track
    add("hit_a", "L", "Contact! Our driver has touched another car!", 1.22, 0.95)
    add("hit_b", "L", "Ooh, that's a big hit for our driver!", 1.22, 0.95)
    add("hitx_a", "X", "That will need a look. Let's hope there's no damage.", 1.14, 0.5)
    add("hitx_b", "X", "That could hurt the lap times from here.", 1.14, 0.45)
    add("off_a", "L", "Wide! Our driver runs off the track!", 1.22, 0.85)
    add("off_b", "L", "Oh, a moment for our driver! Off the circuit there!", 1.22, 0.85)
    add("offx", "X", "Lucky to keep it out of the barriers there.", 1.14, 0.5)
    # battles
    add("chase_a", "L", "Our driver is right on the gearbox of the car ahead!", 1.2, 0.7)
    add("chase_b", "L", "The gap is closing! Our driver is reeling them in!", 1.2, 0.7)
    add("press_a", "L", "Our driver is under real pressure now.", 1.18, 0.6)
    add("press_b", "L", "There's a car right on our driver's tail!", 1.2, 0.65)
    add("battlex", "X", "This is getting good. Watch those braking zones.", 1.14, 0.5)
    # laps, pits, flags, weather
    add("half", "L", "We're halfway through the race.", 1.17, 0.5)
    add("togo5", "L", "Five laps to go!", 1.17, 0.6)
    add("final_a", "L", "Final lap! Here we go!", 1.2, 0.9, 0.1)
    add("final_lead", "L", "Final lap, and our driver leads! Can they hold on?", 1.2, 0.9, 0.12)
    add("pit_in", "L", "Our driver is into the pits.", 1.17, 0.55)
    add("pit_out", "X", "A good stop. Back out on track.", 1.14, 0.45)
    add("sc_out", "L", "The safety car is out!", 1.2, 0.8)
    add("vsc_out", "L", "Virtual safety car! Everyone has to slow down.", 1.2, 0.75)
    add("sc_in", "L", "The safety car comes in this lap. Get ready for the restart!", 1.2, 0.8)
    add("green", "L", "Green flag! We're racing again!", 1.22, 0.9)
    add("rain", "L", "And it's starting to rain!", 1.2, 0.8)
    # quiet spells (the expert)
    add("fill_a", "X", "Tyre management is going to be crucial in the second half of this race.", 1.13, 0.4)
    add("fill_b", "X", "The gaps are fairly stable now. Everyone settling into a rhythm.", 1.13, 0.4)
    add("fill_c", "X", "The track is getting quicker every lap, as more rubber goes down.", 1.13, 0.4)
    add("fill_d", "X", "Strategy could decide this one. Watch for who blinks first in the pit lane.", 1.13, 0.45)
    add("fill_e", "X", "Look at the concentration. One small mistake here, and it's all over.", 1.13, 0.45)
    # the finish
    add("fin_win", "L", "And our driver wins it! What a drive! What an absolute drive!", 1.2, 1.0)
    add("fin_winx", "X", "Unbelievable! A flawless race from start to finish!", 1.14, 0.8)
    add("fin_p2", "L", "Our driver takes the flag in second! On the podium!", 1.2, 0.9)
    add("fin_p3", "L", "Our driver finishes third! A podium!", 1.2, 0.9)
    add("fin_pts", "L", "Our driver crosses the line, and it's points today.", 1.18, 0.6)
    add("fin_out", "L", "Our driver crosses the line. Not the result they wanted today.", 1.17, 0.45)
    add("fin_champ", "L", "And that makes our driver the champion! What a season!", 1.2, 1.0)
    return L
