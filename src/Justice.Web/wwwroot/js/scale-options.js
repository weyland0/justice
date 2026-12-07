const options = document.querySelector('#scale-options');
const template = document.querySelector('#scale-option-template');
let nextIndex = options.children.length;

function refreshOptions() {
    const rows = [...options.children];
    rows.forEach((row, index) => {
        row.querySelector('legend').textContent = 'Сочетание ' + (index + 1);
        row.querySelector('.remove-option').disabled = rows.length === 1;
    });
}

document.querySelector('#add-scale-option').addEventListener('click', () => {
    const row = template.content.cloneNode(true);
    const index = String(nextIndex++);
    row.querySelectorAll('input').forEach(input => {
        input.name = input.name.replace('__index__', index);
        if (input.type === 'hidden') input.value = index;
    });
    options.append(row);
    refreshOptions();
    options.lastElementChild.querySelector('input:not([type=hidden])').focus();
});

options.addEventListener('click', event => {
    if (!event.target.classList.contains('remove-option') || options.children.length === 1) return;
    event.target.closest('fieldset').remove();
    refreshOptions();
    document.querySelector('#add-scale-option').focus();
});

refreshOptions();
