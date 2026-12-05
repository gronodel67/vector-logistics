const contents = document.querySelector('.book-contents');
const wide = window.matchMedia('(min-width: 860px)');
const adjustContents = () => { contents.open = wide.matches; };
adjustContents();
wide.addEventListener('change', adjustContents);

const assistant = document.getElementById('guide-assistant');
if (assistant) {
    const toggle = assistant.querySelector('summary');
    if (location.hash === '#guide-assistant') {
        assistant.open = true;
        toggle.focus({preventScroll: true});
    }
    assistant.addEventListener('keydown', (event) => {
        if (event.key === 'Escape' && assistant.open) {
            event.preventDefault();
            assistant.open = false;
            toggle.focus();
        }
    });
}
