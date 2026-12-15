/** Public surface of the films feature (the reference slice). Other code imports from here, not from inside the folder. */
export { FilmPage } from './pages/FilmPage'
export { useFilm } from './api/useFilm'
export type { Film } from './types'
export { filmFacts } from './filmFacts'
export { useGenres } from './api/useGenres'
export { LANGUAGE_OPTIONS, RUNTIME_OPTIONS } from './filmChoices'
