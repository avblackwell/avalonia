// Moves the simulated values on, as a real backend would.
function speedTimer() {
    Values.speed = (Values.speed + 1) % 200
}
