import { Link } from 'react-router'

export const BackToLogin = () => (
  <p className="text-center text-[12.5px]">
    <Link to="/login" className="inline-flex min-h-11 items-center text-link hover:underline md:min-h-0">
      Volver a iniciar sesión
    </Link>
  </p>
)
