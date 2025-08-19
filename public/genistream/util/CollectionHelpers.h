// Copyright 2023-2024 SICK AG. All rights reserved.
#pragma once

#include <algorithm>
#include <functional>
#include <vector>

namespace genistream { namespace util {

/** \return True if the vector contains the given value. */
template<typename T>
bool contains(const std::vector<T>& vector, const T& value)
{
  return std::find(vector.begin(), vector.end(), value) != vector.end();
}

/** \return True if the vector contains a value matching the predicate. */
template<typename T, class Predicate>
bool contains(const std::vector<T>& vector, Predicate predicate)
{
  return std::find_if(vector.begin(), vector.end(), std::move(predicate))
         != vector.end();
}

}}
