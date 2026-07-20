const localDateTimeFormatter = new Intl.DateTimeFormat(undefined, {
    dateStyle: "medium",
    timeStyle: "medium"
});

document.querySelectorAll("time[data-local-time]").forEach(element => {
    const value = new Date(element.dateTime);
    if (Number.isNaN(value.getTime())) {
        return;
    }

    element.textContent = localDateTimeFormatter.format(value);
    element.title = `${value.toISOString()} (UTC)`;
});
