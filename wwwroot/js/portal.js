// Side menu on small screens.
(function () {
    var body = document.body, burger = document.getElementById('ptBurger'), shade = document.getElementById('ptShade');
    if (burger) burger.addEventListener('click', function () { body.classList.toggle('menu-open'); });
    if (shade) shade.addEventListener('click', function () { body.classList.remove('menu-open'); });
    // flash messages fade after a while
    setTimeout(function () { document.querySelectorAll('.pt-flash.alert-success').forEach(function (a) { a.style.transition = 'opacity .5s'; a.style.opacity = '0'; setTimeout(function () { a.remove(); }, 600); }); }, 4000);
})();
