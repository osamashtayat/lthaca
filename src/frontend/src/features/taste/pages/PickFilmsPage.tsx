import { Link, useNavigate } from 'react-router'
import { FilmPicker } from '../components/FilmPicker'
import { useSubmitTastePicks } from '../api/useSubmitTastePicks'
import { PICKS_MAX, PICKS_MIN } from '../pickLimits'

/** `/taste/pick` (user-only): the solo picker. Picks become likes in My Cinema; then By taste opens with the board. */
export function PickFilmsPage() {
  const navigate = useNavigate()
  const submit = useSubmitTastePicks()
  return (
    <FilmPicker
      intro={
        <div className="flex flex-col gap-2">
          <h1 className="text-4xl font-extrabold tracking-tight">Pick films you love</h1>
          <p className="text-ink-muted">
            Tap {PICKS_MIN} to {PICKS_MAX} films. They go into My Cinema as likes, and By taste starts from them.
          </p>
        </div>
      }
      submitLabel="Use these films"
      isPending={submit.isPending}
      error={submit.error}
      onSubmit={(tmdbIds) => submit.mutate({ tmdbIds }, { onSuccess: () => void navigate('/taste', { replace: true }) })}
      footer={
        <Link to="/taste" className="inline-flex min-h-11 items-center self-start font-bold text-pink-text">
          Back to By taste
        </Link>
      }
    />
  )
}
